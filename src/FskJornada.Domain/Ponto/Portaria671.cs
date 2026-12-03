using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FskJornada.Domain.Ponto;

/// <summary>
/// Leiautes da Portaria MTP 671/2021 (Anexos V e VI, versões publicadas no gov.br): AFD do REP-P e AEJ do
/// programa de tratamento. Tudo em ISO 8859-1, uma linha por registro terminada em CR LF.
/// </summary>
public static class Portaria671
{
    public static readonly Encoding Latin1 = Encoding.Latin1;
    public const string Fim = "\r\n";
    public const string AssinaturaP7s = "ASSINATURA_DIGITAL_EM_ARQUIVO_P7S";

    /// <summary>Data e hora no formato DH: AAAA-MM-ddThh:mm:00ZZZZZ (os segundos vão sempre "00").</summary>
    public static string DataHora(DateTimeOffset instante, TimeZoneInfo fuso)
    {
        var local = TimeZoneInfo.ConvertTime(instante, fuso);
        var o = local.Offset;
        var sinal = o < TimeSpan.Zero ? '-' : '+';
        o = o.Duration();
        return local.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture) + ":00" + sinal + o.Hours.ToString("00") + o.Minutes.ToString("00");
    }

    public static string Data(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Só os dígitos.</summary>
    public static string Digitos(string? s) => s is null ? "" : new string(s.Where(char.IsAsciiDigit).ToArray());

    /// <summary>Campo N de tamanho fixo: zeros à esquerda. Vazio = espaços (campo opcional ausente) ou zeros
    /// (<paramref name="obrigatorio"/>).</summary>
    public static string Num(string? valor, int tamanho, bool obrigatorio = false)
    {
        var d = Digitos(valor);
        if (d.Length == 0) return new string(obrigatorio ? '0' : ' ', tamanho);
        if (d.Length > tamanho) throw new ArgumentException($"Valor numérico maior que {tamanho} posições.");
        return d.PadLeft(tamanho, '0');
    }

    public static string Num(long valor, int tamanho) => Num(valor.ToString(CultureInfo.InvariantCulture), tamanho);

    /// <summary>Campo A de tamanho fixo: alinhado à esquerda, espaços à direita, cortado no tamanho e sem
    /// caracteres fora do ISO 8859-1.</summary>
    public static string Alfa(string? valor, int tamanho)
    {
        var s = Limpar(valor);
        return s.Length >= tamanho ? s[..tamanho] : s.PadRight(tamanho);
    }

    /// <summary>Tira quebras de linha, o separador "|" e o que não existe em ISO 8859-1.</summary>
    public static string Limpar(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return "";
        var sb = new StringBuilder(valor.Length);
        foreach (var c in valor)
        {
            if (c is '\r' or '\n' or '\t' or '|') sb.Append(' ');
            else if (c <= 0xFF && !char.IsControl(c)) sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    /// <summary>CRC-16 CCITT-TRUE (CRC-16/KERMIT), em 4 dígitos hexadecimais maiúsculos.
    /// "123456789" dá 2189.</summary>
    public static string Crc16Kermit(string dados)
    {
        ushort crc = 0;
        foreach (var b in Latin1.GetBytes(dados))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0x8408) : (ushort)(crc >> 1);
        }
        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    /// <summary>Coletor da marcação (campo 6 do registro 7).</summary>
    public static string Coletor(TipoColetor c) => ((int)c).ToString("00", CultureInfo.InvariantCulture);
}

public enum TipoColetor { AplicativoMobile = 1, Navegador = 2, AplicativoDesktop = 3, DispositivoEletronico = 4, Outro = 5 }

/// <summary>Quem é o REP-P: número no INPI e o desenvolvedor.</summary>
public sealed record IdentificacaoRep(string NumeroInpi, string DocumentoDesenvolvedor, string NomeDesenvolvedor, string Email,
                                      string NomePrograma, string Versao)
{
    public string TipoDocumentoDesenvolvedor => Portaria671.Digitos(DocumentoDesenvolvedor).Length == 11 ? "2" : "1";
}

/// <summary>Empregador do arquivo.</summary>
public sealed record EmpregadorArquivo(string Documento, string RazaoSocial, string? Caepf = null, string? Cno = null, string? Local = null)
{
    public string TipoDocumento => Portaria671.Digitos(Documento).Length == 11 ? "2" : "1";
}

/// <summary>Os campos 1 a 7 do registro tipo 7 e o código hash encadeado (SHA-256).</summary>
public static class RegistroAfd7
{
    public const int TamanhoSemHash = 73;

    /// <summary>Campos 1 a 7 (posições 001-073).</summary>
    public static string Campos(long nsr, DateTimeOffset marcacao, string cpf, DateTimeOffset gravacao, TipoColetor coletor, bool offline,
                                TimeZoneInfo fuso)
    {
        var s = Portaria671.Num(nsr, 9) + "7" + Portaria671.DataHora(marcacao, fuso) + Portaria671.Num(cpf, 12)
              + Portaria671.DataHora(gravacao, fuso) + Portaria671.Coletor(coletor) + (offline ? "1" : "0");
        if (s.Length != TamanhoSemHash) throw new InvalidOperationException("Registro tipo 7 com tamanho inválido.");
        return s;
    }

    /// <summary>SHA-256 dos campos 1 a 7 seguidos do hash do registro anterior (quando existe), em hexadecimal minúsculo.</summary>
    public static string Hash(string campos, string? hashAnterior) =>
        Convert.ToHexStringLower(SHA256.HashData(Portaria671.Latin1.GetBytes(campos + (hashAnterior ?? ""))));
}

/// <summary>Monta o AFD de um REP-P: cabeçalho, marcações (tipo 7), trailer e a linha da assinatura.</summary>
public static class Afd
{
    public const string Versao = "004";

    public static string NomeArquivo(IdentificacaoRep rep, EmpregadorArquivo emp) =>
        "AFD" + Portaria671.Num(rep.NumeroInpi, 17, true) + Portaria671.Digitos(emp.Documento) + "REP_P.txt";

    public static string Cabecalho(EmpregadorArquivo emp, IdentificacaoRep rep, DateOnly de, DateOnly ate, DateTimeOffset geradoEm, TimeZoneInfo fuso)
    {
        var cno = emp.Cno ?? emp.Caepf;
        var s = "000000000" + "1" + emp.TipoDocumento + Portaria671.Alfa(Portaria671.Digitos(emp.Documento), 14) + Portaria671.Num(cno, 14)
              + Portaria671.Alfa(emp.RazaoSocial, 150) + Portaria671.Num(rep.NumeroInpi, 17, true) + Portaria671.Data(de) + Portaria671.Data(ate)
              + Portaria671.DataHora(geradoEm, fuso) + Versao + rep.TipoDocumentoDesenvolvedor
              + Portaria671.Num(rep.DocumentoDesenvolvedor, 14, true) + new string(' ', 30);
        return s + Portaria671.Crc16Kermit(s);
    }

    public static string Trailer(int qtd7) =>
        "999999999" + Portaria671.Num(0, 9) + Portaria671.Num(0, 9) + Portaria671.Num(0, 9) + Portaria671.Num(0, 9) + Portaria671.Num(0, 9)
        + Portaria671.Num(qtd7, 9) + "9";

    public static string LinhaAssinatura => Portaria671.Alfa(Portaria671.AssinaturaP7s, 100);

    /// <summary>Arquivo completo (sem a assinatura .p7s, que é gerada à parte sobre estes bytes).</summary>
    public static byte[] Montar(EmpregadorArquivo emp, IdentificacaoRep rep, DateOnly de, DateOnly ate, DateTimeOffset geradoEm,
                                TimeZoneInfo fuso, IEnumerable<string> registros7)
    {
        var sb = new StringBuilder();
        sb.Append(Cabecalho(emp, rep, de, ate, geradoEm, fuso)).Append(Portaria671.Fim);
        var n = 0;
        foreach (var r in registros7) { sb.Append(r).Append(Portaria671.Fim); n++; }
        sb.Append(Trailer(n)).Append(Portaria671.Fim);
        sb.Append(LinhaAssinatura).Append(Portaria671.Fim);
        return Portaria671.Latin1.GetBytes(sb.ToString());
    }
}

/// <summary>
/// AEJ (Anexo VI): campos separados por "|" (sem "|" depois do último), ISO 8859-1, CR LF.
/// O chamador adiciona os registros na ordem do leiaute; o trailer conta cada tipo.
/// </summary>
public sealed class Aej
{
    public const string Versao = "002";
    private readonly StringBuilder _sb = new();
    private readonly int[] _qtd = new int[9];

    private Aej Linha(int tipo, params string?[] campos)
    {
        _sb.Append(tipo.ToString("00", CultureInfo.InvariantCulture));
        foreach (var c in campos) _sb.Append('|').Append(Portaria671.Limpar(c));
        _sb.Append(Portaria671.Fim);
        if (tipo is >= 1 and <= 8) _qtd[tipo]++;
        return this;
    }

    public Aej Cabecalho(EmpregadorArquivo emp, DateOnly de, DateOnly ate, DateTimeOffset geradoEm, TimeZoneInfo fuso) =>
        Linha(1, emp.TipoDocumento, Portaria671.Digitos(emp.Documento), Portaria671.Digitos(emp.Caepf), Portaria671.Digitos(emp.Cno),
              Trunc(emp.RazaoSocial, 150), Portaria671.Data(de), Portaria671.Data(ate), Portaria671.DataHora(geradoEm, fuso), Versao);

    public Aej Rep(int id, IdentificacaoRep rep) => Linha(2, Id(id), "3", Portaria671.Num(rep.NumeroInpi, 17, true));

    public Aej Vinculo(int id, string cpf, string nome) => Linha(3, Id(id), Portaria671.Digitos(cpf).PadLeft(11, '0'), Trunc(nome, 150));

    /// <summary>Horário contratual: duração em minutos e os pares entrada/saída em hhmm.</summary>
    public Aej HorarioContratual(string codigo, int duracaoMin, IReadOnlyList<(TimeOnly Entrada, TimeOnly Saida)> pares)
    {
        var campos = new List<string?> { Trunc(codigo, 30), duracaoMin.ToString(CultureInfo.InvariantCulture) };
        foreach (var (e, s) in pares) { campos.Add(Hhmm(e)); campos.Add(Hhmm(s)); }
        return Linha(4, campos.ToArray());
    }

    /// <summary>Marcação: tpMarc E/S/D, fonte O (original do REP), I (incluída), P, X ou T.</summary>
    public Aej Marcacao(int vinculo, DateTimeOffset quando, TimeZoneInfo fuso, int? idRep, char tipo, int seqPar, char fonte,
                        string? codHorario, string? motivo) =>
        Linha(5, Id(vinculo), Portaria671.DataHora(quando, fuso), idRep is null ? "" : Id(idRep.Value), tipo.ToString(),
              seqPar.ToString("000", CultureInfo.InvariantCulture), fonte.ToString(), Trunc(codHorario, 30), Trunc(motivo, 150));

    public Aej MatriculaEsocial(int vinculo, string matricula) => Linha(6, Id(vinculo), Trunc(matricula, 30));

    /// <summary>1 = DSR, 2 = falta não justificada, 3 = movimento no banco de horas (1 inclusão, 2 compensação),
    /// 4 = folga compensatória de feriado.</summary>
    public Aej Ausencia(int vinculo, int tipo, DateOnly data, int? minutos = null, int? tipoMovBanco = null) =>
        Linha(7, Id(vinculo), tipo.ToString(CultureInfo.InvariantCulture), Portaria671.Data(data),
              minutos?.ToString(CultureInfo.InvariantCulture) ?? "", tipoMovBanco?.ToString(CultureInfo.InvariantCulture) ?? "");

    public Aej Programa(IdentificacaoRep rep) =>
        Linha(8, Trunc(rep.NomePrograma, 150), Trunc(rep.Versao, 8), rep.TipoDocumentoDesenvolvedor, Portaria671.Num(rep.DocumentoDesenvolvedor, rep.TipoDocumentoDesenvolvedor == "2" ? 11 : 14, true),
              Trunc(rep.NomeDesenvolvedor, 150), Trunc(rep.Email, 50));

    public int Quantidade(int tipo) => _qtd[tipo];

    public byte[] Concluir()
    {
        _sb.Append("99");
        for (var t = 1; t <= 8; t++) _sb.Append('|').Append(_qtd[t].ToString(CultureInfo.InvariantCulture));
        _sb.Append(Portaria671.Fim);
        _sb.Append(Afd.LinhaAssinatura).Append(Portaria671.Fim);
        return Portaria671.Latin1.GetBytes(_sb.ToString());
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Hhmm(TimeOnly t) => t.ToString("HHmm", CultureInfo.InvariantCulture);
    private static string Trunc(string? s, int max) { var l = Portaria671.Limpar(s); return l.Length > max ? l[..max] : l; }
}

/// <summary>Hash AFD de uma marcação, gravado junto do registro (append-only, como a marcação).</summary>
public class MarcacaoAfd
{
    private MarcacaoAfd() { }

    public MarcacaoAfd(Guid tenantId, Guid marcacaoId, long nsr, string campos, string hash)
    {
        TenantId = tenantId;
        MarcacaoId = marcacaoId;
        Nsr = nsr;
        Campos = campos;
        Hash = hash;
    }

    public Guid MarcacaoId { get; private set; }
    public Guid TenantId { get; private set; }
    public long Nsr { get; private set; }
    /// <summary>Campos 1 a 7 do registro tipo 7, como entram no AFD.</summary>
    public string Campos { get; private set; } = null!;
    public string Hash { get; private set; } = null!;
    public string Linha => Campos + Hash;
}
