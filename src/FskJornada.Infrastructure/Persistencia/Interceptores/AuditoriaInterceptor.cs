using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Auditoria;
using FskJornada.Domain.Comum;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FskJornada.Infrastructure.Persistencia.Interceptores;

/// <summary>Antes de salvar: carimba tenant e datas, bloqueia escrita em outra empresa e grava
/// o antes/depois de cada entidade em auditoria.audit_log, na mesma transação.</summary>
public sealed class AuditoriaInterceptor(IContextoExecucao contexto, IRelogio relogio) : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private static readonly HashSet<string> CamposDeControle =
        [nameof(Entidade.CriadoEm), nameof(Entidade.CriadoPor), nameof(Entidade.AtualizadoEm), nameof(Entidade.AtualizadoPor), "Versao"];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Processar(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Processar(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Processar(DbContext? db)
    {
        if (db is null) return;
        db.ChangeTracker.DetectChanges();
        var agora = relogio.Agora;
        var registros = new List<AuditLog>();

        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            // Refresh token é rastro técnico de sessão (sem dado de negócio): não polui a auditoria.
            // Marcação já é um registro imutável e encadeado: copiá-la na auditoria só duplicaria dados.
            if (entry.Entity is AuditLog or Domain.Core.RefreshToken or Domain.Core.RedefinicaoSenha or Domain.Ponto.Marcacao || entry.State is EntityState.Detached or EntityState.Unchanged) continue;

            if (entry.Entity is EntidadeDoTenant) GarantirTenant(entry);
            if (entry.Entity is Entidade) CarimbarDatas(entry, agora);

            // O histórico do ajuste e a foto do espelho já são registros próprios e imutáveis: recebem
            // empresa e datas, mas não são copiados para a auditoria.
            if (entry.Entity is Domain.Ponto.AjusteEvento or Domain.Ponto.EspelhoFechado or Domain.Ponto.VerificacaoCadeia) continue;
            // Assinatura é dado da plataforma, alterado pela FSK de fora da empresa: o histórico próprio
            // (EventoAssinatura) é a trilha; a auditoria da empresa (RLS) não aceitaria a linha.
            if (entry.Entity is Domain.Core.Assinatura or Domain.Core.EventoAssinatura) continue;

            var acao = entry.State switch
            {
                EntityState.Added => "INSERIR",
                EntityState.Modified => "ALTERAR",
                EntityState.Deleted => "EXCLUIR",
                _ => null,
            };
            if (acao is null) continue;

            var (antes, depois) = Diferenca(entry);
            if (entry.State == EntityState.Modified && depois.Count == 0) continue;

            var tenantDaLinha = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "TenantId")?.CurrentValue as Guid?;
            registros.Add(new AuditLog(
                tenantDaLinha ?? contexto.TenantId, contexto.UsuarioId, acao,
                entry.Metadata.ClrType.Name, ChaveComoTexto(entry),
                antes.Count == 0 ? null : JsonSerializer.Serialize(antes, Json),
                depois.Count == 0 ? null : JsonSerializer.Serialize(depois, Json),
                contexto.Ip, contexto.UserAgent, contexto.CorrelationId, agora));
        }

        db.Set<AuditLog>().AddRange(registros);
    }

    private void GarantirTenant(EntityEntry entry)
    {
        var tenant = entry.Property(nameof(EntidadeDoTenant.TenantId));
        if (entry.State == EntityState.Added)
        {
            if ((Guid)tenant.CurrentValue! == Guid.Empty)
                tenant.CurrentValue = contexto.TenantId ?? throw new TenantNaoInformadoException();
            return;
        }

        if (contexto.TenantId is { } ativo && (Guid)tenant.OriginalValue! != ativo)
            throw new DomainException("Registro pertence a outra empresa.", "tenant_divergente");
        if (tenant.IsModified)
            throw new DomainException("A empresa de um registro não pode ser alterada.", "tenant_imutavel");
    }

    private void CarimbarDatas(EntityEntry entry, DateTimeOffset agora)
    {
        if (entry.State == EntityState.Added)
        {
            entry.Property(nameof(Entidade.CriadoEm)).CurrentValue = agora;
            entry.Property(nameof(Entidade.CriadoPor)).CurrentValue = contexto.UsuarioId;
        }
        else if (entry.State == EntityState.Modified)
        {
            entry.Property(nameof(Entidade.AtualizadoEm)).CurrentValue = agora;
            entry.Property(nameof(Entidade.AtualizadoPor)).CurrentValue = contexto.UsuarioId;
        }
    }

    private static (Dictionary<string, object?> Antes, Dictionary<string, object?> Depois) Diferenca(EntityEntry entry)
    {
        var antes = new Dictionary<string, object?>();
        var depois = new Dictionary<string, object?>();

        foreach (var p in entry.Properties)
        {
            var nome = p.Metadata.Name;
            if (CamposDeControle.Contains(nome) || NaoAuditar(p.Metadata.PropertyInfo)) continue;

            switch (entry.State)
            {
                case EntityState.Added:
                    depois[nome] = p.CurrentValue;
                    break;
                case EntityState.Deleted:
                    antes[nome] = p.OriginalValue;
                    break;
                case EntityState.Modified when p.IsModified && !Equals(p.OriginalValue, p.CurrentValue):
                    antes[nome] = p.OriginalValue;
                    depois[nome] = p.CurrentValue;
                    break;
            }
        }
        return (antes, depois);
    }

    private static bool NaoAuditar(PropertyInfo? pi) => pi?.GetCustomAttribute<NaoAuditarAttribute>() is not null;

    private static string ChaveComoTexto(EntityEntry entry) =>
        string.Join("|", entry.Metadata.FindPrimaryKey()!.Properties.Select(p => entry.Property(p.Name).CurrentValue));
}
