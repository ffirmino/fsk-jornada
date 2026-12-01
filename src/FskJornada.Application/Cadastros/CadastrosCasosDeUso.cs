using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Cadastros;

// ---------- Empresa ----------
public sealed record EmpresaDto(
    Guid Id, string RazaoSocial, string? NomeFantasia, string Cnpj, string FusoHorario,
    RegimeTributario RegimeTributario, bool ExigeHomologacaoIndividual, string? TemaPrimaria, string? TemaDestaque);

public sealed record AtualizarEmpresa(string? NomeFantasia, string FusoHorario, RegimeTributario RegimeTributario, bool ExigeHomologacaoIndividual);
public sealed record DefinirTemaEmpresa(string? Primaria, string? Destaque);

public sealed class EmpresaCasosDeUso(IJornadaDbContext db, IContextoExecucao contexto)
{
    public async Task<EmpresaDto> ObterAsync(CancellationToken ct) => Mapear(await CarregarAsync(ct));

    public async Task<EmpresaDto> AtualizarAsync(AtualizarEmpresa cmd, CancellationToken ct)
    {
        var t = await CarregarAsync(ct);
        t.AtualizarDados(cmd.NomeFantasia, cmd.FusoHorario, cmd.RegimeTributario, cmd.ExigeHomologacaoIndividual);
        await db.SaveChangesAsync(ct);
        return Mapear(t);
    }

    public async Task<EmpresaDto> DefinirTemaAsync(DefinirTemaEmpresa cmd, CancellationToken ct)
    {
        var t = await CarregarAsync(ct);
        t.DefinirTema(cmd.Primaria, cmd.Destaque);
        await db.SaveChangesAsync(ct);
        return Mapear(t);
    }

    private async Task<Tenant> CarregarAsync(CancellationToken ct)
    {
        var id = contexto.TenantId ?? throw new TenantNaoInformadoException();
        return await db.Tenants.FirstAsync(t => t.Id == id, ct);
    }

    private static EmpresaDto Mapear(Tenant t) => new(t.Id, t.RazaoSocial, t.NomeFantasia, t.Cnpj, t.FusoHorario,
        t.RegimeTributario, t.ExigeHomologacaoIndividual, t.TemaPrimaria, t.TemaDestaque);
}

// ---------- Usuários da empresa ----------
public sealed record UsuarioDto(Guid Id, string Nome, string Email, IReadOnlyList<Perfil> Perfis, Guid? ColaboradorId,
                                bool Ativo, DateTimeOffset? UltimoLoginEm);

public sealed record CriarUsuario(string Nome, string Email, string? SenhaInicial, IReadOnlyList<Perfil> Perfis, Guid? ColaboradorId);
public sealed record AlterarAcesso(IReadOnlyList<Perfil> Perfis, Guid? ColaboradorId);

/// <summary>Usuário é global (um e-mail); aqui se gerencia o vínculo dele com a empresa ativa.
/// Convite por e-mail entra no bloco 2b; por ora o Admin define a senha inicial.</summary>
public sealed class UsuarioCasosDeUso(IJornadaDbContext db, IContextoExecucao contexto, IHasherSenha hasher)
{
    public async Task<IReadOnlyList<UsuarioDto>> ListarAsync(CancellationToken ct)
    {
        var tenantId = Tenant();
        return await (from v in db.UsuariosTenants
                      join u in db.Usuarios on v.UsuarioId equals u.Id
                      where v.TenantId == tenantId
                      orderby u.Nome
                      select new UsuarioDto(u.Id, u.Nome, u.Email, v.Perfis, v.ColaboradorId, v.Ativo, u.UltimoLoginEm))
                     .ToListAsync(ct);
    }

    public async Task<UsuarioDto> CriarAsync(CriarUsuario cmd, CancellationToken ct)
    {
        var tenantId = Tenant();
        var email = Usuario.NormalizarEmail(cmd.Email);
        await ValidarColaboradorAsync(cmd.ColaboradorId, ct);

        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (usuario is null)
        {
            PoliticaSenha.Validar(cmd.SenhaInicial);
            usuario = new Usuario(cmd.Nome, email);
            usuario.DefinirSenhaHash(hasher.Gerar(cmd.SenhaInicial!));
            db.Usuarios.Add(usuario);
        }
        else if (await db.UsuariosTenants.AnyAsync(v => v.UsuarioId == usuario.Id && v.TenantId == tenantId, ct))
        {
            throw new DomainException("Esse e-mail já tem acesso a esta empresa.", "usuario_duplicado");
        }

        var vinculo = new UsuarioTenant(usuario.Id, tenantId, cmd.Perfis, cmd.ColaboradorId);
        db.UsuariosTenants.Add(vinculo);
        await VincularColaboradorAsync(cmd.ColaboradorId, usuario.Id, ct);
        await db.SaveChangesAsync(ct);
        return new UsuarioDto(usuario.Id, usuario.Nome, usuario.Email, vinculo.Perfis, vinculo.ColaboradorId, true, usuario.UltimoLoginEm);
    }

    public async Task<UsuarioDto> AlterarAcessoAsync(Guid usuarioId, AlterarAcesso cmd, CancellationToken ct)
    {
        var vinculo = await VinculoAsync(usuarioId, ct);
        if (usuarioId == contexto.UsuarioId && !cmd.Perfis.Contains(Perfil.Admin) && vinculo.Perfis.Contains(Perfil.Admin))
            throw new DomainException("Você não pode remover o seu próprio perfil de Admin.", "auto_rebaixamento");

        await ValidarColaboradorAsync(cmd.ColaboradorId, ct);
        vinculo.DefinirPerfis(cmd.Perfis);
        vinculo.VincularColaborador(cmd.ColaboradorId);
        await VincularColaboradorAsync(cmd.ColaboradorId, usuarioId, ct);
        await db.SaveChangesAsync(ct);
        return (await ListarAsync(ct)).First(u => u.Id == usuarioId);
    }

    public async Task DefinirAtivoAsync(Guid usuarioId, bool ativo, CancellationToken ct)
    {
        if (usuarioId == contexto.UsuarioId && !ativo)
            throw new DomainException("Você não pode desativar o seu próprio acesso.", "auto_desativacao");
        var vinculo = await VinculoAsync(usuarioId, ct);
        if (ativo) vinculo.Reativar(); else vinculo.Desativar();
        await db.SaveChangesAsync(ct);
    }

    private Guid Tenant() => contexto.TenantId ?? throw new TenantNaoInformadoException();

    private async Task<UsuarioTenant> VinculoAsync(Guid usuarioId, CancellationToken ct)
    {
        var tenantId = Tenant();
        return await db.UsuariosTenants.FirstOrDefaultAsync(v => v.UsuarioId == usuarioId && v.TenantId == tenantId, ct)
               ?? throw new DomainException("Usuário não encontrado nesta empresa.", "nao_encontrado");
    }

    private async Task ValidarColaboradorAsync(Guid? colaboradorId, CancellationToken ct)
    {
        if (colaboradorId is { } id && !await db.Colaboradores.AnyAsync(c => c.Id == id, ct))
            throw new DomainException("Colaborador não encontrado.", "colaborador_inexistente");
    }

    private async Task VincularColaboradorAsync(Guid? colaboradorId, Guid usuarioId, CancellationToken ct)
    {
        if (colaboradorId is not { } id) return;
        var c = await db.Colaboradores.FirstAsync(x => x.Id == id, ct);
        c.VincularUsuario(usuarioId);
    }
}

// ---------- Equipes ----------
public sealed record EquipeDto(Guid Id, string Nome, Guid? EquipePaiId, Guid? GestorColaboradorId, string? GestorNome, int Membros, bool Ativo);
public sealed record SalvarEquipe(string Nome, Guid? EquipePaiId, Guid? GestorColaboradorId);

public sealed class EquipeCasosDeUso(IJornadaDbContext db)
{
    public async Task<IReadOnlyList<EquipeDto>> ListarAsync(CancellationToken ct) =>
        await db.Equipes.AsNoTracking().OrderBy(e => e.Nome)
            .Select(e => new EquipeDto(e.Id, e.Nome, e.EquipePaiId, e.GestorColaboradorId,
                db.Colaboradores.Where(c => c.Id == e.GestorColaboradorId).Select(c => c.Nome).FirstOrDefault(),
                db.Colaboradores.Count(c => c.EquipeId == e.Id && c.Ativo), e.Ativo))
            .ToListAsync(ct);

    public async Task<EquipeDto> CriarAsync(SalvarEquipe cmd, CancellationToken ct)
    {
        var e = new Equipe(cmd.Nome, cmd.EquipePaiId);
        await ValidarAsync(e, cmd, ct);
        e.DefinirGestor(cmd.GestorColaboradorId);
        db.Equipes.Add(e);
        await db.SaveChangesAsync(ct);
        return (await ListarAsync(ct)).First(x => x.Id == e.Id);
    }

    public async Task<EquipeDto> AtualizarAsync(Guid id, SalvarEquipe cmd, CancellationToken ct)
    {
        var e = await db.Equipes.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new DomainException("Equipe não encontrada.", "nao_encontrado");
        await ValidarAsync(e, cmd, ct);
        e.Renomear(cmd.Nome);
        e.MoverPara(cmd.EquipePaiId);
        e.DefinirGestor(cmd.GestorColaboradorId);
        await db.SaveChangesAsync(ct);
        return (await ListarAsync(ct)).First(x => x.Id == e.Id);
    }

    public async Task DefinirAtivaAsync(Guid id, bool ativa, CancellationToken ct)
    {
        var e = await db.Equipes.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new DomainException("Equipe não encontrada.", "nao_encontrado");
        if (!ativa && await db.Colaboradores.AnyAsync(c => c.EquipeId == id && c.Ativo, ct))
            throw new DomainException("Mova os colaboradores antes de desativar a equipe.", "equipe_com_membros");
        if (ativa) e.Reativar(); else e.Desativar();
        await db.SaveChangesAsync(ct);
    }

    private async Task ValidarAsync(Equipe e, SalvarEquipe cmd, CancellationToken ct)
    {
        if (cmd.EquipePaiId is { } pai)
        {
            // Sobe a árvore a partir do pai: se encontrar a própria equipe, haveria ciclo.
            Guid? atual = pai;
            for (var i = 0; atual is { } a && i < 50; i++)
            {
                if (a == e.Id) throw new DomainException("Essa hierarquia criaria um ciclo.", "hierarquia_invalida");
                atual = await db.Equipes.Where(x => x.Id == a).Select(x => x.EquipePaiId).FirstOrDefaultAsync(ct);
                if (i == 0 && !await db.Equipes.AnyAsync(x => x.Id == pai, ct))
                    throw new DomainException("Equipe superior não encontrada.", "nao_encontrado");
            }
        }
        if (cmd.GestorColaboradorId is { } g && !await db.Colaboradores.AnyAsync(c => c.Id == g && c.Ativo, ct))
            throw new DomainException("Gestor não encontrado.", "colaborador_inexistente");
    }
}

// ---------- Colaboradores ----------
public sealed record ColaboradorDto(
    Guid Id, string Nome, string Cpf, string? Matricula, string? Cargo, Guid EstabelecimentoId, string Estabelecimento,
    Guid? EquipeId, string? Equipe, TipoVinculo TipoVinculo, DateOnly DataAdmissao, DateOnly? DataDesligamento,
    Guid? UsuarioId, bool Ativo, Guid? JornadaId, string? Jornada);

public sealed record SalvarColaborador(
    string Nome, string Cpf, string? Matricula, string? Cargo, Guid EstabelecimentoId, Guid? EquipeId,
    TipoVinculo TipoVinculo, DateOnly DataAdmissao, Guid? JornadaId = null);

public sealed record DesligarColaborador(DateOnly Data);

public sealed class ColaboradorCasosDeUso(IJornadaDbContext db)
{
    public async Task<IReadOnlyList<ColaboradorDto>> ListarAsync(string? busca, Guid? equipeId, bool? ativo, CancellationToken ct)
    {
        var q = db.Colaboradores.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var b = busca.Trim();
            var bMin = b.ToLower();
            var digitos = Documento.SomenteDigitos(b);
            q = q.Where(c => c.Nome.ToLower().Contains(bMin) || (c.Matricula != null && c.Matricula == b)
                             || (digitos.Length > 0 && c.Cpf.StartsWith(digitos)));
        }
        if (equipeId is { } eq) q = q.Where(c => c.EquipeId == eq);
        if (ativo is { } a) q = q.Where(c => c.Ativo == a);

        return await Projetar(q.OrderBy(c => c.Nome)).ToListAsync(ct);
    }

    public async Task<ColaboradorDto?> ObterAsync(Guid id, CancellationToken ct) =>
        await Projetar(db.Colaboradores.AsNoTracking().Where(c => c.Id == id)).FirstOrDefaultAsync(ct);

    public async Task<ColaboradorDto> CriarAsync(SalvarColaborador cmd, CancellationToken ct)
    {
        await ValidarAsync(cmd, null, ct);
        var c = new Colaborador(cmd.Nome, cmd.Cpf, cmd.EstabelecimentoId, cmd.TipoVinculo, cmd.DataAdmissao);
        c.Atualizar(cmd.Nome, cmd.Matricula, cmd.Cargo, cmd.EstabelecimentoId, cmd.TipoVinculo, cmd.DataAdmissao);
        c.AlocarEquipe(cmd.EquipeId);
        c.DefinirJornada(cmd.JornadaId);
        db.Colaboradores.Add(c);
        await db.SaveChangesAsync(ct);
        return (await ObterAsync(c.Id, ct))!;
    }

    public async Task<ColaboradorDto> AtualizarAsync(Guid id, SalvarColaborador cmd, CancellationToken ct)
    {
        var c = await db.Colaboradores.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new DomainException("Colaborador não encontrado.", "nao_encontrado");
        if (Documento.SomenteDigitos(cmd.Cpf) != c.Cpf)
            throw new DomainException("O CPF não pode ser alterado; cadastre um novo colaborador.", "cpf_imutavel");
        await ValidarAsync(cmd, id, ct);
        c.Atualizar(cmd.Nome, cmd.Matricula, cmd.Cargo, cmd.EstabelecimentoId, cmd.TipoVinculo, cmd.DataAdmissao);
        c.AlocarEquipe(cmd.EquipeId);
        c.DefinirJornada(cmd.JornadaId);
        await db.SaveChangesAsync(ct);
        return (await ObterAsync(id, ct))!;
    }

    public async Task<ColaboradorDto> DesligarAsync(Guid id, DesligarColaborador cmd, CancellationToken ct)
    {
        var c = await db.Colaboradores.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new DomainException("Colaborador não encontrado.", "nao_encontrado");
        c.Desligar(cmd.Data);
        await db.SaveChangesAsync(ct);
        return (await ObterAsync(id, ct))!;
    }

    private async Task ValidarAsync(SalvarColaborador cmd, Guid? id, CancellationToken ct)
    {
        var cpf = Documento.Cpf(cmd.Cpf);
        if (await db.Colaboradores.AnyAsync(c => c.Cpf == cpf && c.Id != id, ct))
            throw new DomainException("Já existe um colaborador com esse CPF nesta empresa.", "cpf_duplicado");
        if (!await db.Estabelecimentos.AnyAsync(e => e.Id == cmd.EstabelecimentoId && e.Ativo, ct))
            throw new DomainException("Estabelecimento não encontrado.", "estabelecimento_inexistente");
        if (cmd.EquipeId is { } eq && !await db.Equipes.AnyAsync(e => e.Id == eq && e.Ativo, ct))
            throw new DomainException("Equipe não encontrada.", "equipe_inexistente");
        if (cmd.JornadaId is { } jo && !await db.Jornadas.AnyAsync(j => j.Id == jo && j.Ativo, ct))
            throw new DomainException("Jornada não encontrada.", "jornada_inexistente");
    }

    private IQueryable<ColaboradorDto> Projetar(IQueryable<Colaborador> q) =>
        from c in q
        join e in db.Estabelecimentos on c.EstabelecimentoId equals e.Id
        join eq in db.Equipes on c.EquipeId equals eq.Id into eqs
        from eq in eqs.DefaultIfEmpty()
        join jo in db.Jornadas on c.JornadaId equals jo.Id into jos
        from jo in jos.DefaultIfEmpty()
        select new ColaboradorDto(c.Id, c.Nome, c.Cpf, c.Matricula, c.Cargo, c.EstabelecimentoId, e.Nome,
            c.EquipeId, eq == null ? null : eq.Nome, c.TipoVinculo, c.DataAdmissao, c.DataDesligamento, c.UsuarioId, c.Ativo,
            c.JornadaId, jo == null ? null : jo.Nome);
}
