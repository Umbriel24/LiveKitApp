using System.Text.Json;

namespace LiveKitApp.Backend.Contracts;

//Metadati salvati nella stanza LiveKit alla creazione e riletti nell'elenco delle stanze
public record RoomMetadata(string? DisplayName) {
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    //Nome da mostrare: le stanze senza metadati validi (es. create da altri strumenti) usano il fallback
    public static string ReadDisplayName(string? metadata, string fallback) {
        if (string.IsNullOrWhiteSpace(metadata)) return fallback;

        try {
            var displayName = JsonSerializer.Deserialize<RoomMetadata>(metadata, JsonOptions)?.DisplayName;
            return string.IsNullOrWhiteSpace(displayName) ? fallback : displayName;
        } catch (JsonException) {
            return fallback;
        }
    }
}
