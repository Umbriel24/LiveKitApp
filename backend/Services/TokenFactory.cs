using Livekit.Server.Sdk.Dotnet;
using LiveKitApp.Backend.Contracts;
using Microsoft.Extensions.Options;

namespace LiveKitApp.Backend.Services;

//Factory che crea i token per i client da Unity e da Browser.
public class TokenFactory {
    private readonly LiveKitOptions _options;
    
    public TokenFactory(IOptions<LiveKitOptions> options) {
        _options = options.Value;
    }

    //Token con publish di microfono e schermo. Serve anche "screen_share_audio": il browser può condividere
    //lo schermo con il suo audio e, se quella traccia viene rifiutata, il client LiveKit ferma anche il video
    public TokenResult CreateHostToken(string identity, string room, string name) {
        return CreateToken(identity, room, name, new List<string> { "microphone", "screen_share", "screen_share_audio" });
    }
    
    //Token con publish del solo audio
    public TokenResult CreateViewerToken(string identity, string room, string name) {
        return CreateToken(identity, room, name, new List<string> {"microphone"});
    }

    private TokenResult CreateToken(string identity, string room, string name, List<string> sources) {
        var token = new AccessToken(_options.ApiKey, _options.ApiSecret)
            .WithName(name)
            .WithIdentity(identity)
            .WithGrants(new VideoGrants {
                CanSubscribe = true,
                CanPublishSources = sources,
                RoomJoin = true,
                Room = room
            });
        return new TokenResult(token.ToJwt(), _options.PublicUrl);
    }
}