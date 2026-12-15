using FskJornada.Application.Abstracoes;
using FskJornada.Application.Comum;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FskJornada.Application.Autenticacao;

/// <summary>Dados mostrados na página pública de nova senha.</summary>
public sealed record RedefinicaoPublica(string Nome, string EmailMascarado, DateTimeOffset ExpiraEm);

/// <summary>Link gerado pelo administrador. <see cref="Link"/> volta uma única vez, para repassar por outro canal.</summary>
public sealed record LinkRedefinicao(string Link, DateTimeOffset ExpiraEm, bool EmailEnviado);

/// <summary>
/// "Esqueci minha senha". A pessoa informa o e-mail e recebe um link (1 hora, uso único) para criar uma
/// senha nova. A resposta é sempre a mesma, exista ou não o e-mail, para a tela não revelar quem tem conta.
/// O administrador também pode gerar o link (24 horas) para repassar quando o e-mail não estiver configurado.
/// Trocar a senha encerra as sessões abertas da pessoa no portal, no app e na extensão.
/// </summary>
public sealed class RedefinicaoSenhaCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IHasherSenha hasher, IEmissorTokens tokens,
    IEnviadorEmail email, IConfiguracaoPortal portal, IRelogio relogio, ILogger<RedefinicaoSenhaCasosDeUso> log)
{
    /// <summary>Intervalo mínimo entre dois pedidos do mesmo e-mail (evita lotar a caixa de alguém).</summary>
    public static readonly TimeSpan IntervaloMinimo = TimeSpan.FromMinutes(2);

    private static readonly DomainException Invalido =
        new("Este link expirou ou já foi usado. Peça um novo em \"Esqueci minha senha\".", "redefinicao_invalida");

    /// <summary>Pedido feito na tela de login. Nunca diz se o e-mail existe.</summary>
    public async Task SolicitarAsync(string? emailInformado, CancellationToken ct)
    {
        var emailNormal = Usuario.NormalizarEmail(emailInformado);
        if (string.IsNullOrEmpty(emailNormal) || !emailNormal.Contains('@')) return;

        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == emailNormal, ct);
        if (usuario is null || !usuario.Ativo)
        {
            log.LogInformation("Pedido de nova senha para e-mail sem conta ativa.");
            return;
        }

        var agora = relogio.Agora;
        var recente = await db.RedefinicoesSenha.AnyAsync(r => r.UsuarioId == usuario.Id && r.CriadoEm > agora - IntervaloMinimo, ct);
        if (recente)
        {
            log.LogInformation("Pedido de nova senha repetido em menos de {Minutos} minutos para {UsuarioId}; ignorado.",
                IntervaloMinimo.TotalMinutes, usuario.Id);
            return;
        }

        var (link, pedido) = await CriarAsync(usuario.Id, RedefinicaoSenha.ValidadePedido, null, agora, ct);
        await EnviarAsync(Modelos.Pedido(usuario.Nome, usuario.Email, link, pedido.ExpiraEm), ct);
    }

    /// <summary>Administrador da empresa gera o link para alguém que tem acesso a ela.</summary>
    public async Task<LinkRedefinicao> GerarPeloAdministradorAsync(Guid usuarioId, CancellationToken ct)
    {
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        if (!await db.UsuariosTenants.AnyAsync(v => v.UsuarioId == usuarioId && v.TenantId == tenantId, ct))
            throw new DomainException("Usuário não encontrado nesta empresa.", "nao_encontrado");
        var usuario = await db.Usuarios.FirstAsync(u => u.Id == usuarioId, ct);
        if (!usuario.Ativo) throw new DomainException("Este usuário está inativo. Reative antes de gerar a nova senha.", "usuario_inativo");

        var (link, pedido) = await CriarAsync(usuario.Id, RedefinicaoSenha.ValidadeAdministrador, contexto.UsuarioId, relogio.Agora, ct);
        var enviado = await EnviarAsync(Modelos.PeloAdministrador(usuario.Nome, usuario.Email, link, pedido.ExpiraEm), ct);
        return new LinkRedefinicao(link, pedido.ExpiraEm, enviado);
    }

    /// <summary>Página pública: para quem é o link (e-mail mascarado).</summary>
    public async Task<RedefinicaoPublica> ObterAsync(string token, CancellationToken ct)
    {
        var pedido = await PorTokenAsync(token, ct);
        var usuario = await db.Usuarios.AsNoTracking().FirstAsync(u => u.Id == pedido.UsuarioId, ct);
        return new RedefinicaoPublica(usuario.Nome, Mascarar(usuario.Email), pedido.ExpiraEm);
    }

    /// <summary>Grava a senha nova, libera bloqueio por tentativas e encerra as sessões abertas.</summary>
    public async Task<string> RedefinirAsync(string token, string? senha, CancellationToken ct)
    {
        var pedido = await PorTokenAsync(token, ct);
        PoliticaSenha.Validar(senha);
        var agora = relogio.Agora;

        var usuario = await db.Usuarios.FirstAsync(u => u.Id == pedido.UsuarioId, ct);
        if (!usuario.Ativo) throw Invalido;
        usuario.RedefinirSenha(hasher.Gerar(senha!));
        pedido.Usar(agora);

        // Outros links ainda válidos da mesma pessoa deixam de valer.
        var outros = await db.RedefinicoesSenha
            .Where(r => r.UsuarioId == usuario.Id && r.Id != pedido.Id && r.UsadoEm == null && r.CanceladoEm == null)
            .ToListAsync(ct);
        outros.ForEach(r => r.Cancelar(agora));

        // Quem estava com a senha antiga (ou com o celular perdido) sai de todos os aparelhos.
        var sessoes = await db.RefreshTokens.Where(r => r.UsuarioId == usuario.Id && r.RevogadoEm == null).ToListAsync(ct);
        sessoes.ForEach(r => r.Revogar(agora));

        await db.SaveChangesAsync(ct);
        log.LogInformation("Senha redefinida para {UsuarioId}; {Sessoes} sessão(ões) encerrada(s).", usuario.Id, sessoes.Count);
        await EnviarAsync(Modelos.Confirmacao(usuario.Nome, usuario.Email, portal.UrlBase), ct);
        return usuario.Email;
    }

    private async Task<(string Link, RedefinicaoSenha Pedido)> CriarAsync(
        Guid usuarioId, TimeSpan validade, Guid? geradoPor, DateTimeOffset agora, CancellationToken ct)
    {
        // Um link válido por vez: o novo substitui os anteriores.
        var abertos = await db.RedefinicoesSenha
            .Where(r => r.UsuarioId == usuarioId && r.UsadoEm == null && r.CanceladoEm == null).ToListAsync(ct);
        abertos.ForEach(r => r.Cancelar(agora));

        var token = tokens.NovoRefresh();
        var pedido = new RedefinicaoSenha(usuarioId, tokens.Hash(token), agora, validade, geradoPor);
        db.RedefinicoesSenha.Add(pedido);
        await db.SaveChangesAsync(ct);
        return ($"{portal.UrlBase.TrimEnd('/')}/redefinir-senha?token={Uri.EscapeDataString(token)}", pedido);
    }

    private async Task<RedefinicaoSenha> PorTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token)) throw Invalido;
        var hash = tokens.Hash(token);
        var pedido = await db.RedefinicoesSenha.FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        if (pedido is null || !pedido.Valido(relogio.Agora)) throw Invalido;
        return pedido;
    }

    /// <summary>"fabio@live.com" vira "fa***@live.com": confirma para quem é sem expor o e-mail inteiro.</summary>
    internal static string Mascarar(string email)
    {
        var arroba = email.IndexOf('@');
        if (arroba <= 0) return "***";
        var nome = email[..arroba];
        var visivel = nome.Length <= 2 ? nome[..1] : nome[..2];
        return $"{visivel}***{email[arroba..]}";
    }

    private async Task<bool> EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        try
        {
            await email.EnviarAsync(m, ct);
            return true;
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Falha ao enviar o e-mail de troca de senha.");
            return false;
        }
    }

    private static class Modelos
    {
        private static string Hora(DateTimeOffset d) => d.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy 'às' HH:mm");

        public static MensagemEmail Pedido(string nome, string para, string link, DateTimeOffset expira)
        {
            var corpo = $"""
                <p>Olá, {ModeloEmail.H(nome)}!</p>
                <p>Recebemos um pedido para criar uma senha nova no <b>FSK Jornada</b>. Use o botão abaixo até {Hora(expira)}; o link funciona uma vez só.</p>
                {ModeloEmail.Botao(link, "Criar senha nova")}
                <p>Se não foi você, ignore este e-mail: a sua senha atual continua valendo.</p>
                <p style="font-size:12px;color:#5f6f74">Se o botão não funcionar, copie este endereço no navegador:<br>{ModeloEmail.H(link)}</p>
                """;
            return new MensagemEmail(para, nome, "FSK Jornada: criar senha nova", ModeloEmail.Moldura(corpo),
                $"Olá, {nome}! Para criar uma senha nova no FSK Jornada, abra até {Hora(expira)}: {link} . Se não foi você, ignore.");
        }

        public static MensagemEmail PeloAdministrador(string nome, string para, string link, DateTimeOffset expira)
        {
            var corpo = $"""
                <p>Olá, {ModeloEmail.H(nome)}!</p>
                <p>O administrador da sua empresa liberou a criação de uma senha nova no <b>FSK Jornada</b>. Use o botão abaixo até {Hora(expira)}.</p>
                {ModeloEmail.Botao(link, "Criar senha nova")}
                <p style="font-size:12px;color:#5f6f74">Se o botão não funcionar, copie este endereço no navegador:<br>{ModeloEmail.H(link)}</p>
                """;
            return new MensagemEmail(para, nome, "FSK Jornada: criar senha nova", ModeloEmail.Moldura(corpo),
                $"Olá, {nome}! Crie uma senha nova no FSK Jornada até {Hora(expira)}: {link}");
        }

        public static MensagemEmail Confirmacao(string nome, string para, string urlPortal)
        {
            var corpo = $"""
                <p>Olá, {ModeloEmail.H(nome)}!</p>
                <p>A senha do seu acesso ao <b>FSK Jornada</b> foi trocada. Por segurança, você saiu do portal, do app e da extensão: entre de novo com a senha nova.</p>
                {ModeloEmail.Botao(urlPortal, "Entrar no FSK Jornada")}
                <p>Se você não trocou a senha, fale com o administrador da sua empresa.</p>
                """;
            return new MensagemEmail(para, nome, "FSK Jornada: sua senha foi trocada", ModeloEmail.Moldura(corpo),
                $"Olá, {nome}! A senha do seu FSK Jornada foi trocada. Se não foi você, fale com o administrador.");
        }
    }
}
