namespace FskJornada.Mobile.Modelos;

// Cópias enxutas dos DTOs da API, só com o que o app usa. Os nomes batem com o JSON (camelCase) da API.

public sealed record SessaoEmitida(string AccessToken, DateTimeOffset AccessExpiraEm, string RefreshToken, DateTimeOffset RefreshExpiraEm, Guid TenantId);

public sealed record Empresa(Guid Id, string Nome);

public sealed record Eu(Guid UsuarioId, string Nome, string Email, Guid? ColaboradorId, Empresa EmpresaAtiva, IReadOnlyList<string> Permissoes);

public sealed record DispositivoRegistrado(Guid Id, string Token);

public sealed record MarcacaoDoDia(Guid Id, long Nsr, string Hora, string Tipo, string Origem, bool? ForaCerca, int? DistanciaM,
                                   bool Offline, bool? GpsSimulado, bool Selfie = false);

public sealed record MarcacoesDeHoje(DateOnly Data, string? Jornada, string? HorarioPrevisto, int MinutosPrevistos,
                                     IReadOnlyList<MarcacaoDoDia> Marcacoes, string ProximoTipo, bool TemColaborador,
                                     string Selfie = "Desligada");

public sealed record Comprovante(Guid Id, long Nsr, DateTime DataHora, string Fuso, string Tipo, string Hash, string Origem,
                                 bool? ForaCerca, int? DistanciaM, string? Estabelecimento, string Empresa, string Colaborador, bool Selfie = false);

/// <summary>Corpo de POST /marcacoes. A hora oficial é a do servidor; a do celular só vale quando <see cref="Offline"/>.</summary>
public sealed record NovaMarcacao(decimal? Latitude, decimal? Longitude, int? PrecisaoM, DateTimeOffset HoraDispositivo,
                                  bool Offline, bool? BiometriaOk, string? Autenticador, bool? GpsSimulado, string? Selfie = null);

// ---------- Espelho ----------

public sealed record MarcacaoEspelho(DateTime Local, string Origem, bool? ForaCerca, bool Offline);

public sealed record Ocorrencia(string Codigo, string Descricao, bool Inconsistencia);

public sealed record DiaEspelho(DateOnly Data, string Tipo, string? Feriado, string Situacao, IReadOnlyList<MarcacaoEspelho> Marcacoes,
                                int MinutosPrevistos, int MinutosTrabalhados, int Saldo, IReadOnlyList<Ocorrencia> Ocorrencias);

public sealed record TotaisEspelho(int MinutosPrevistos, int MinutosTrabalhados, int HeUtil, int HeDescanso, int Atrasos, int FaltasDias,
                                   int Saldo, int DiasTrabalhados, int DiasInconsistentes);

public sealed record Espelho(string Competencia, DateOnly De, DateOnly Ate, bool SemJornada, IReadOnlyList<DiaEspelho> Dias, TotaisEspelho? Totais);

// ---------- Aceite do espelho fechado ----------

/// <summary>Situacao nula = ainda não respondeu; "Aceito" (definitivo) ou "Contestado".</summary>
public sealed record Aceite(Guid PeriodoId, string Competencia, DateOnly Inicio, DateOnly Fim, int NumeroFechamento, string? Situacao,
                            string? Motivo, DateTimeOffset? RespondidoEm, bool PodeResponder);

public sealed record ResponderAceiteBody(string Situacao, string? Motivo, string Origem);

// ---------- Atestados ----------

/// <summary>Atestado como o colaborador vê (a leitura da IA é só do RH). Tipo: Afastamento | Comparecimento.</summary>
public sealed record AtestadoApp(Guid Id, string Tipo, DateOnly Inicio, DateOnly Fim, int Dias, TimeOnly? HoraInicio, TimeOnly? HoraFim,
                                 string Status, string? MotivoDecisao, DateTimeOffset EnviadoEm, bool PodeCancelar);

/// <summary>Campos do envio (o arquivo vai à parte, no multipart).</summary>
public sealed record NovoAtestado(string Tipo, DateOnly Inicio, DateOnly Fim, TimeOnly? HoraInicio, TimeOnly? HoraFim, string? Observacao);

/// <summary>Erro da API (ProblemDetails): <c>title</c> é a mensagem para a pessoa, <c>codigo</c> o motivo.</summary>
public sealed record Problema(string? Title, string? Codigo, int? Status);

// ---------- Corpos de requisição ----------

public sealed record LoginBody(string Email, string Senha);
public sealed record EsqueciSenhaBody(string Email);
public sealed record RefreshBody(string RefreshToken);
public sealed record DispositivoBody(string Nome, string Tipo);

/// <summary>
/// JSON gerado na compilação (source generator). No Release o app é "trimado" e o System.Text.Json por reflexão
/// fica desligado; com este contexto a serialização funciona igual em Debug e Release, e mais rápido.
/// Todo tipo que vai ou volta da API precisa estar listado aqui.
/// </summary>
[System.Text.Json.Serialization.JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[System.Text.Json.Serialization.JsonSerializable(typeof(SessaoEmitida))]
[System.Text.Json.Serialization.JsonSerializable(typeof(Eu))]
[System.Text.Json.Serialization.JsonSerializable(typeof(DispositivoRegistrado))]
[System.Text.Json.Serialization.JsonSerializable(typeof(MarcacoesDeHoje))]
[System.Text.Json.Serialization.JsonSerializable(typeof(Comprovante))]
[System.Text.Json.Serialization.JsonSerializable(typeof(NovaMarcacao))]
[System.Text.Json.Serialization.JsonSerializable(typeof(Espelho))]
[System.Text.Json.Serialization.JsonSerializable(typeof(Problema))]
[System.Text.Json.Serialization.JsonSerializable(typeof(LoginBody))]
[System.Text.Json.Serialization.JsonSerializable(typeof(EsqueciSenhaBody))]
[System.Text.Json.Serialization.JsonSerializable(typeof(RefreshBody))]
[System.Text.Json.Serialization.JsonSerializable(typeof(DispositivoBody))]
[System.Text.Json.Serialization.JsonSerializable(typeof(Aceite))]
[System.Text.Json.Serialization.JsonSerializable(typeof(AtestadoApp))]
[System.Text.Json.Serialization.JsonSerializable(typeof(List<AtestadoApp>))]
[System.Text.Json.Serialization.JsonSerializable(typeof(ResponderAceiteBody))]
public sealed partial class JsonApi : System.Text.Json.Serialization.JsonSerializerContext;
