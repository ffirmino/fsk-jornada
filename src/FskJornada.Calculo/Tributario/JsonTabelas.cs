using System.Text.Json;

namespace FskJornada.Calculo.Tributario;

/// <summary>Formato do JSON das tabelas legais no banco (camelCase). Usado ao semear e ao ler.</summary>
public static class JsonTabelas
{
    public static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public static string Serializar<T>(T tabela) => JsonSerializer.Serialize(tabela, Opcoes);
    public static T Ler<T>(string json) => JsonSerializer.Deserialize<T>(json, Opcoes)
                                          ?? throw new InvalidOperationException($"Tabela {typeof(T).Name} vazia.");
}
