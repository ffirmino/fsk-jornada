namespace FskJornada.Mobile.Servicos;

public enum SituacaoBiometria { Confirmada, Cancelada, Indisponivel, Erro }

/// <param name="Autenticador">"biometria" (digital/rosto) ou "credencial_aparelho" (PIN, padrão, senha do celular).</param>
public sealed record ResultadoBiometria(SituacaoBiometria Situacao, string? Autenticador = null, string? Mensagem = null);

/// <summary>
/// Confirma que quem segura o celular é o dono, com a digital/rosto ou o bloqueio de tela do aparelho.
/// Nada biométrico sai do celular: o app só fica sabendo se deu certo e de que jeito.
/// A implementação do Android está em Platforms/Android/BiometriaAndroid.cs.
/// </summary>
public interface IBiometria
{
    bool Disponivel { get; }
    Task<ResultadoBiometria> ConfirmarAsync(string titulo, string subtitulo);
}
