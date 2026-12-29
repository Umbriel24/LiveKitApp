using System.Buffers.Text;
using System.Text.Json;

namespace LiveKitApp.Backend.Tests;

//Legge il payload di un token LiveKit, senza verificarne la firma
internal sealed class LiveKitJwt {
    private readonly JsonElement _payload;

    public LiveKitJwt(string token) {
        using var document = JsonDocument.Parse(Base64Url.DecodeFromChars(token.Split('.')[1]));
        _payload = document.RootElement.Clone();
    }

    public string? Identity => _payload.GetProperty("sub").GetString();
    public string? Name => _payload.GetProperty("name").GetString();

    private JsonElement Video => _payload.GetProperty("video");
    public string? Room => Video.GetProperty("room").GetString();
    public bool RoomJoin => Video.GetProperty("roomJoin").GetBoolean();
    public string[] PublishSources =>
        Video.GetProperty("canPublishSources").EnumerateArray().Select(s => s.GetString()!).ToArray();
}
