using System.Net.Http.Headers;
using System.Net.Http.Json;
using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using FskJornada.Infrastructure.Persistencia;
using FskJornada.Infrastructure.Seguranca;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace FskJornada.Api.IntegrationTests.Infra;

/// <summary>Sobe um PostgreSQL real (Testcontainers) ou usa um servidor existente via variável
/// FSK_TEST_PG (conexão de superusuário). Cria um banco novo, o papel fsk_app e aplica as migrations.</summary>
public sealed class BancoFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _admin = string.Empty;
    private string _nomeBanco = string.Empty;

    public string ConnDono { get; private set; } = string.Empty;
    public string ConnApp { get; private set; } = string.Empty;
    public const string ChaveGatilho = "chave-do-gatilho-de-teste-0123456789abcdef";
    public const string Senha = "Teste@123";
    public Guid EmpresaA { get; private set; }
    public Guid EmpresaB { get; private set; }

    // Usuários criados direto no banco para os testes.
    public const string AdminA = "admin.a@teste.local";      // Admin + RH na empresa A
    public const string AdminB = "admin.b@teste.local";      // Admin + RH na empresa B
    public const string OperadorA = "operador.a@teste.local"; // Operador na A
    public const string Multi = "multi@teste.local";          // Admin na A e na B
    public const string Bloqueio = "bloqueio@teste.local";    // usado só no teste de bloqueio
    public const string Convidavel = "convidavel@teste.local"; // Operador na A, recebe acesso à B no teste de convite
    public const string SuperAdmin = "super@teste.local";     // Admin na A e administrador do sistema
    public WebApplicationFactory<Program> Api { get; private set; } = null!;
    public CaixaDeEmail Emails { get; } = new();
    public ExtratorFalso Extrator { get; } = new();

    public async Task InitializeAsync()
    {
        _admin = Environment.GetEnvironmentVariable("FSK_TEST_PG") ?? await SubirContainerAsync();
        _nomeBanco = "fsk_teste_" + Guid.NewGuid().ToString("N")[..8];

        await ExecutarAsync(_admin, $"CREATE DATABASE {_nomeBanco}");
        await ExecutarAsync(_admin, """
            DO $$ BEGIN
              IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'fsk_app') THEN
                CREATE ROLE fsk_app LOGIN PASSWORD 'fsk_app_teste' NOSUPERUSER NOBYPASSRLS;
              ELSE
                ALTER ROLE fsk_app LOGIN PASSWORD 'fsk_app_teste';
              END IF;
            END $$;
            """);

        ConnDono = new NpgsqlConnectionStringBuilder(_admin) { Database = _nomeBanco }.ConnectionString;
        ConnApp = new NpgsqlConnectionStringBuilder(ConnDono) { Username = "fsk_app", Password = "fsk_app_teste" }.ConnectionString;

        await Infrastructure.DependencyInjection.AplicarMigrationsAsync(ConnDono);
        (EmpresaA, EmpresaB) = await CriarEmpresasEUsuariosAsync();

        Api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Default", ConnApp);
            b.UseSetting("ConnectionStrings:Migrations", ConnDono);
            b.UseSetting("Banco:AplicarMigrationsNaInicializacao", "false");
            b.UseSetting("Jwt:Chave", "chave-de-teste-com-pelo-menos-32-bytes-0123456789");
            b.UseSetting("Seguranca:LoginPorMinuto", "10000");
            b.UseSetting("Seguranca:RefreshPorMinuto", "10000");
            b.UseSetting("Portal:Url", "http://portal.teste");
            b.UseSetting("Ponto:IntervaloMinimoSegundos", "1");
            b.UseSetting("Rotinas:Habilitadas", "false");
            b.UseSetting("Rotinas:ChaveGatilho", ChaveGatilho);
            b.UseSetting("Selfie:Chave", "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=");
            b.UseSetting("Armazenamento:Pasta", Path.Combine(Path.GetTempPath(), "fsk-anexos-testes"));
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton<IEnviadorEmail>(Emails);
                s.AddSingleton<IExtratorAtestado>(Extrator);
            });
        });
    }

    public async Task DisposeAsync()
    {
        await Api.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        if (_container is not null) await _container.DisposeAsync();
        else await ExecutarAsync(_admin, $"DROP DATABASE IF EXISTS {_nomeBanco} WITH (FORCE)");
    }

    public HttpClient Anonimo() => Api.CreateClient();

    public async Task<Sessao> EntrarAsync(string email, Guid? empresa = null)
    {
        var resp = await Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = Senha, tenantId = empresa });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<Sessao>())!;
    }

    /// <summary>Cliente HTTP já autenticado como o usuário (na empresa indicada ou na primeira dele).</summary>
    public async Task<HttpClient> ClienteDeAsync(string email, Guid? empresa = null) =>
        ClienteCom((await EntrarAsync(email, empresa)).AccessToken);

    public HttpClient ClienteCom(string accessToken)
    {
        var c = Api.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return c;
    }

    /// <summary>Conexão crua como fsk_app, com app.tenant_id já definido (ou vazio).</summary>
    public async Task<NpgsqlConnection> ConexaoAppAsync(Guid? empresa)
    {
        var conn = new NpgsqlConnection(ConnApp);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", conn);
        cmd.Parameters.AddWithValue("t", empresa?.ToString() ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
        return conn;
    }

    private async Task<string> SubirContainerAsync()
    {
        _container = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await _container.StartAsync();
        return _container.GetConnectionString();
    }

    private async Task<(Guid, Guid)> CriarEmpresasEUsuariosAsync()
    {
        var options = new DbContextOptionsBuilder<JornadaDbContext>()
            .UseNpgsql(ConnDono).UseSnakeCaseNamingConvention().Options;
        await using var db = new JornadaDbContext(options);
        var a = new Tenant("Empresa A Ltda", "11222333000181");
        var b = new Tenant("Empresa B Ltda", "11444777000161");
        db.Tenants.AddRange(a, b);

        var hasher = new HasherSenha();
        void Usuario(string email, params (Tenant T, Perfil[] Perfis)[] vinculos)
        {
            var u = new Usuario(email.Split('@')[0], email);
            if (email == SuperAdmin) u.TornarSuperAdmin();
            u.DefinirSenhaHash(hasher.Gerar(Senha));
            db.Usuarios.Add(u);
            foreach (var (t, perfis) in vinculos) db.UsuariosTenants.Add(new UsuarioTenant(u.Id, t.Id, perfis));
        }

        Usuario(AdminA, (a, [Perfil.Admin, Perfil.RH]));
        Usuario(AdminB, (b, [Perfil.Admin, Perfil.RH]));
        Usuario(OperadorA, (a, [Perfil.Operador]));
        Usuario(Multi, (a, [Perfil.Admin]), (b, [Perfil.Admin]));
        Usuario(Bloqueio, (a, [Perfil.Operador]));
        Usuario(Convidavel, (a, [Perfil.Operador]));
        Usuario(SuperAdmin, (a, [Perfil.Admin]));
        await db.SaveChangesAsync();
        return (a.Id, b.Id);
    }

    private static async Task ExecutarAsync(string conn, string sql)
    {
        await using var c = new NpgsqlConnection(conn);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }
}

/// <summary>Captura os e-mails em memória no lugar do SMTP.</summary>
public sealed class CaixaDeEmail : IEnviadorEmail
{
    private readonly List<MensagemEmail> _mensagens = [];
    public Task EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        lock (_mensagens) _mensagens.Add(m);
        return Task.CompletedTask;
    }
    public IReadOnlyList<MensagemEmail> Todos()
    {
        lock (_mensagens) return _mensagens.ToList();
    }

    public MensagemEmail Ultimo(string para)
    {
        lock (_mensagens) return _mensagens.Last(m => m.Para == para);
    }
}

/// <summary>IA de mentira: devolve o que o teste mandar (por nome do arquivo enviado não dá; vai pela ordem).</summary>
public sealed class ExtratorFalso : IExtratorAtestado
{
    private readonly Queue<Func<Domain.Ponto.ExtracaoAtestado>> _respostas = new();
    public bool Disponivel => true;
    public string Modelo => "modelo-de-teste";
    public int Chamadas { get; private set; }

    public void Responder(Domain.Ponto.ExtracaoAtestado e) { lock (_respostas) _respostas.Enqueue(() => e); }
    public void Falhar() { lock (_respostas) _respostas.Enqueue(() => throw new HttpRequestException("IA fora do ar")); }

    public Task<Domain.Ponto.ExtracaoAtestado> ExtrairAsync(byte[] conteudo, string tipoConteudo, CancellationToken ct)
    {
        Func<Domain.Ponto.ExtracaoAtestado> r;
        lock (_respostas) { Chamadas++; r = _respostas.Count > 0 ? _respostas.Dequeue() : throw new InvalidOperationException("Sem resposta preparada"); }
        return Task.FromResult(r());
    }
}

public sealed record EmpresaResumo(Guid Id, string Nome);
public sealed record Sessao(string AccessToken, DateTimeOffset AccessExpiraEm, string? RefreshToken,
                            DateTimeOffset RefreshExpiraEm, Guid TenantId, List<EmpresaResumo> Empresas);

[CollectionDefinition(Nome)]
public sealed class ColecaoBanco : ICollectionFixture<BancoFixture>
{
    public const string Nome = "banco";
}
