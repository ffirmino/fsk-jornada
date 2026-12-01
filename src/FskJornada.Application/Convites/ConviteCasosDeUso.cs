using System.Net;
using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Convites;

public sealed record Convidar(string Nome, string Email, IReadOnlyList<Perfil> Perfis, Guid? ColaboradorId);

/// <summary>Tipo "Convite": e-mail enviado com link para criar senha (o link volta aqui uma única vez,
/// para o Admin poder repassar por outro canal). Tipo "AcessoLiberado": o e-mail já tinha conta e
/// ganhou acesso na hora.</summary>
public sealed record ResultadoConvite(string Tipo, Guid? ConviteId, string? Link, bool EmailEnviado);

public sealed record ConviteDto(Guid Id, string Nome, string Email, IReadOnlyList<Perfil> Perfis, DateTimeOffset ExpiraEm, bool Expirado);

public sealed record ConvitePublico(string Nome, string Email, string Empresa, DateTimeOffset ExpiraEm);

public sealed class ConviteCasosDeUso(
    IJornadaDbContext db, IContextoSessao sessao, IHasherSenha hasher, IEmissorTokens tokens,
    IEnviadorEmail email, IConfiguracaoPortal portal, IRelogio relogio)
{
    private static readonly DomainException Invalido = new("Este convite expirou ou já foi usado. Peça um novo ao administrador.", "convite_invalido");

    public async Task<ResultadoConvite> ConvidarAsync(Convidar cmd, CancellationToken ct)
    {
        var tenantId = sessao.TenantId ?? throw new TenantNaoInformadoException();
        var emailNormal = Usuario.NormalizarEmail(cmd.Email);
        if (cmd.ColaboradorId is { } col && !await db.Colaboradores.AnyAsync(c => c.Id == col, ct))
            throw new DomainException("Colaborador não encontrado.", "colaborador_inexistente");
        var empresa = await db.Tenants.FirstAsync(t => t.Id == tenantId, ct);

        // Já tem conta (em outra empresa): libera o acesso direto e avisa por e-mail.
        var existente = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == emailNormal, ct);
        if (existente is not null)
        {
            if (await db.UsuariosTenants.AnyAsync(v => v.UsuarioId == existente.Id && v.TenantId == tenantId, ct))
                throw new DomainException("Esse e-mail já tem acesso a esta empresa.", "usuario_duplicado");
            db.UsuariosTenants.Add(new UsuarioTenant(existente.Id, tenantId, cmd.Perfis, cmd.ColaboradorId));
            await VincularColaboradorAsync(cmd.ColaboradorId, existente.Id, ct);
            await db.SaveChangesAsync(ct);
            var enviado = await EnviarAsync(Modelos.AcessoLiberado(existente.Nome, existente.Email, empresa, portal.UrlBase), ct);
            return new ResultadoConvite("AcessoLiberado", null, null, enviado);
        }

        var agora = relogio.Agora;
        var token = tokens.NovoRefresh();
        var convite = await db.Convites.FirstOrDefaultAsync(c => c.Email == emailNormal && c.AceitoEm == null && c.CanceladoEm == null, ct);
        if (convite is null)
        {
            convite = new Convite(cmd.Nome, emailNormal, cmd.Perfis, cmd.ColaboradorId, tokens.Hash(token), agora);
            db.Convites.Add(convite);
        }
        else
        {
            // Um convite pendente por e-mail: refazer o convite troca o token e renova o prazo.
            db.Convites.Remove(convite);
            convite = new Convite(cmd.Nome, emailNormal, cmd.Perfis, cmd.ColaboradorId, tokens.Hash(token), agora);
            db.Convites.Add(convite);
        }
        await db.SaveChangesAsync(ct);

        var link = Link(token);
        var ok = await EnviarAsync(Modelos.Convite(convite.Nome, convite.Email, empresa, link, convite.ExpiraEm), ct);
        return new ResultadoConvite("Convite", convite.Id, link, ok);
    }

    public async Task<IReadOnlyList<ConviteDto>> ListarPendentesAsync(CancellationToken ct)
    {
        var agora = relogio.Agora;
        var lista = await db.Convites.AsNoTracking().Where(c => c.AceitoEm == null && c.CanceladoEm == null)
            .OrderByDescending(c => c.CriadoEm).ToListAsync(ct);
        return lista.Select(c => new ConviteDto(c.Id, c.Nome, c.Email, c.Perfis, c.ExpiraEm, c.ExpiraEm <= agora)).ToList();
    }

    public async Task<ResultadoConvite> ReenviarAsync(Guid id, CancellationToken ct)
    {
        var convite = await db.Convites.FirstOrDefaultAsync(c => c.Id == id, ct)
                      ?? throw new DomainException("Convite não encontrado.", "nao_encontrado");
        var token = tokens.NovoRefresh();
        convite.Renovar(tokens.Hash(token), relogio.Agora);
        await db.SaveChangesAsync(ct);
        var empresa = await db.Tenants.FirstAsync(t => t.Id == convite.TenantId, ct);
        var link = Link(token);
        var ok = await EnviarAsync(Modelos.Convite(convite.Nome, convite.Email, empresa, link, convite.ExpiraEm), ct);
        return new ResultadoConvite("Convite", convite.Id, link, ok);
    }

    public async Task CancelarAsync(Guid id, CancellationToken ct)
    {
        var convite = await db.Convites.FirstOrDefaultAsync(c => c.Id == id, ct)
                      ?? throw new DomainException("Convite não encontrado.", "nao_encontrado");
        convite.Cancelar(relogio.Agora);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Página pública do convite: quem foi convidado e para qual empresa.</summary>
    public async Task<ConvitePublico> ObterPublicoAsync(string token, CancellationToken ct)
    {
        var convite = await PorTokenAsync(token, ct);
        var empresa = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == convite.TenantId, ct);
        return new ConvitePublico(convite.Nome, convite.Email, empresa.NomeExibicao, convite.ExpiraEm);
    }

    /// <summary>Cria a conta com a senha escolhida. Devolve e-mail e empresa para o login automático.</summary>
    public async Task<(string Email, Guid TenantId)> AceitarAsync(string token, string senha, CancellationToken ct)
    {
        var convite = await PorTokenAsync(token, ct);
        PoliticaSenha.Validar(senha);
        if (await db.Usuarios.AnyAsync(u => u.Email == convite.Email, ct))
            throw new DomainException("Já existe uma conta com este e-mail. Peça para o administrador liberar o acesso.", "usuario_duplicado");

        var usuario = new Usuario(convite.Nome, convite.Email);
        usuario.DefinirSenhaHash(hasher.Gerar(senha));
        sessao.Assumir(usuario.Id, convite.TenantId);

        db.Usuarios.Add(usuario);
        db.UsuariosTenants.Add(new UsuarioTenant(usuario.Id, convite.TenantId, convite.Perfis, convite.ColaboradorId));
        await VincularColaboradorAsync(convite.ColaboradorId, usuario.Id, ct);
        convite.Aceitar(usuario.Id, relogio.Agora);
        await db.SaveChangesAsync(ct);
        return (usuario.Email, convite.TenantId);
    }

    private async Task<Convite> PorTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token)) throw Invalido;
        var hash = tokens.Hash(token);
        // Sem empresa ativa ainda: busca pelo hash ignorando o filtro de tenant.
        var convite = await db.Convites.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.TokenHash == hash, ct);
        if (convite is null || !convite.Pendente(relogio.Agora)) throw Invalido;
        return convite;
    }

    private async Task VincularColaboradorAsync(Guid? colaboradorId, Guid usuarioId, CancellationToken ct)
    {
        if (colaboradorId is not { } id) return;
        var c = await db.Colaboradores.FirstOrDefaultAsync(x => x.Id == id, ct);
        c?.VincularUsuario(usuarioId);
    }

    private string Link(string token) => $"{portal.UrlBase.TrimEnd('/')}/convite?token={Uri.EscapeDataString(token)}";

    private async Task<bool> EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        try
        {
            await email.EnviarAsync(m, ct);
            return true;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false; // o convite continua válido; o Admin pode copiar o link ou reenviar
        }
    }

    private static class Modelos
    {
        public static MensagemEmail Convite(string nome, string emailPara, Tenant empresa, string link, DateTimeOffset expira)
        {
            var corpo = $"""
                <p>Olá, {H(nome)}!</p>
                <p><b>{H(empresa.NomeExibicao)}</b> convidou você para o <b>FSK Jornada</b>, o sistema de ponto da empresa.</p>
                <p>Crie sua senha pelo botão abaixo. O convite vale até {expira.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy 'às' HH:mm}.</p>
                {Botao(empresa, link, "Criar minha senha")}
                <p style="font-size:12px;color:#5f6f74">Se o botão não funcionar, copie este endereço no navegador:<br>{H(link)}</p>
                """;
            return new MensagemEmail(emailPara, nome, $"Convite para o FSK Jornada — {empresa.NomeExibicao}", Moldura(empresa, corpo),
                $"Olá, {nome}! {empresa.NomeExibicao} convidou você para o FSK Jornada. Crie sua senha em: {link}");
        }

        public static MensagemEmail AcessoLiberado(string nome, string emailPara, Tenant empresa, string urlPortal)
        {
            var corpo = $"""
                <p>Olá, {H(nome)}!</p>
                <p>Você agora também tem acesso a <b>{H(empresa.NomeExibicao)}</b> no FSK Jornada. Entre com o seu e-mail e senha de sempre e escolha a empresa no menu lateral.</p>
                {Botao(empresa, urlPortal, "Abrir o FSK Jornada")}
                """;
            return new MensagemEmail(emailPara, nome, $"Acesso liberado — {empresa.NomeExibicao}", Moldura(empresa, corpo),
                $"Olá, {nome}! Você agora tem acesso a {empresa.NomeExibicao} no FSK Jornada: {urlPortal}");
        }

        private static string Moldura(Tenant empresa, string corpo) => $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;background:#eef3f1;padding:32px">
              <div style="max-width:520px;margin:0 auto;background:#fff;border-radius:20px;overflow:hidden">
                <div style="background:{empresa.TemaPrimaria ?? "#1f4d45"};color:#fff;padding:22px 28px;font-weight:700;font-size:18px">FSK Jornada</div>
                <div style="padding:24px 28px;color:#1d2a2e;font-size:15px;line-height:1.5">{corpo}</div>
              </div>
            </div>
            """;

        private static string Botao(Tenant empresa, string link, string texto) =>
            $"""<p style="margin:24px 0"><a href="{H(link)}" style="background:{empresa.TemaDestaque ?? "#d4a62a"};color:#1d2a2e;text-decoration:none;font-weight:700;padding:12px 24px;border-radius:999px;display:inline-block">{texto}</a></p>""";

        private static string H(string s) => WebUtility.HtmlEncode(s);
    }
}
