using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Ponto;

/// <summary>O que o usuário pode fazer no ponto, montado na API a partir das permissões do JWT.</summary>
public sealed record Acesso(EscopoEspelho Escopo, bool PodeAprovar, bool PodeHomologar, bool PodeFechar, string Perfil)
{
    public static Acesso De(IReadOnlyCollection<Domain.Core.Perfil> perfis)
    {
        var p = Permissoes.De(perfis);
        var escopo = p.Contains(Permissoes.EspelhoTodos) ? EscopoEspelho.Todos
            : p.Contains(Permissoes.EspelhoEquipe) ? EscopoEspelho.Equipe
            : EscopoEspelho.Proprio;
        // Perfil "mais alto" para o histórico do ajuste.
        var perfil = new[] { Domain.Core.Perfil.RH, Domain.Core.Perfil.Coordenador, Domain.Core.Perfil.Admin, Domain.Core.Perfil.Operador }.FirstOrDefault(perfis.Contains);
        return new Acesso(escopo, p.Contains(Permissoes.AjusteAprovar), p.Contains(Permissoes.AjusteHomologar),
            p.Contains(Permissoes.PeriodoFechar), perfis.Count == 0 ? "Operador" : perfil.ToString());
    }

    public Ator Ator(Guid usuarioId, string? ip) => new(usuarioId, Perfil, ip);
}

/// <summary>Quem enxerga quem: o próprio colaborador, a árvore das equipes que o usuário gere
/// (coordenador) ou todos (RH). Usado pelo espelho, pelos ajustes e pelas marcações.</summary>
public sealed class EscopoColaboradores(IJornadaDbContext db, IContextoExecucao contexto)
{
    private Guid? _proprio;
    private bool _proprioCarregado;
    private HashSet<Guid>? _visiveis;

    public Guid UsuarioId => contexto.UsuarioId ?? throw new AcessoNegadoException("Não autenticado.", "nao_autenticado");

    public async Task<Guid?> ColaboradorDoUsuarioAsync(CancellationToken ct)
    {
        if (_proprioCarregado) return _proprio;
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        _proprio = await db.UsuariosTenants.AsNoTracking()
            .Where(v => v.UsuarioId == UsuarioId && v.TenantId == tenantId && v.Ativo)
            .Select(v => v.ColaboradorId).FirstOrDefaultAsync(ct);
        _proprioCarregado = true;
        return _proprio;
    }

    /// <summary>Colaboradores das equipes que o usuário gere, descendo pela árvore (sem ele mesmo).</summary>
    public async Task<HashSet<Guid>> VisiveisAsync(CancellationToken ct)
    {
        if (_visiveis is not null) return _visiveis;
        var proprio = await ColaboradorDoUsuarioAsync(ct);
        if (proprio is null) return _visiveis = [];
        var equipes = await db.Equipes.AsNoTracking().Select(e => new { e.Id, e.EquipePaiId, e.GestorColaboradorId }).ToListAsync(ct);
        var fila = new Queue<Guid>(equipes.Where(e => e.GestorColaboradorId == proprio).Select(e => e.Id));
        var arvore = new HashSet<Guid>();
        while (fila.TryDequeue(out var id))
        {
            if (!arvore.Add(id)) continue;
            foreach (var filha in equipes.Where(e => e.EquipePaiId == id)) fila.Enqueue(filha.Id);
        }
        var ids = await db.Colaboradores.AsNoTracking().Where(c => c.EquipeId != null && arvore.Contains(c.EquipeId.Value))
            .Select(c => c.Id).ToListAsync(ct);
        return _visiveis = ids.Where(i => i != proprio).ToHashSet();
    }

    /// <summary>Vê o espelho/ajustes de outra pessoa (sem contar o próprio).</summary>
    public async Task<bool> GereAsync(Guid colaboradorId, EscopoEspelho escopo, CancellationToken ct)
    {
        if (await ColaboradorDoUsuarioAsync(ct) == colaboradorId) return false;
        return escopo == EscopoEspelho.Todos || (escopo == EscopoEspelho.Equipe && (await VisiveisAsync(ct)).Contains(colaboradorId));
    }

    public async Task GarantirAcessoAsync(Guid colaboradorId, EscopoEspelho escopo, CancellationToken ct)
    {
        if (await ColaboradorDoUsuarioAsync(ct) == colaboradorId) return;
        if (await GereAsync(colaboradorId, escopo, ct)) return;
        throw new AcessoNegadoException("Você não tem acesso a este colaborador.", "sem_permissao", 403);
    }
}
