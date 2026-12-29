using LiveKitApp.Backend.Services;
using Microsoft.Extensions.Options;

namespace LiveKitApp.Backend.Tests;

public class TokenFactoryTests {
    private readonly TokenFactory _factory = new(Options.Create(new LiveKitOptions {
        ApiKey = "test-key",
        ApiSecret = "test-secret-di-almeno-32-caratteri!!",
        InternalUrl = "http://livekit.internal:7880",
        PublicUrl = "ws://livekit.public:7880"
    }));

    [Fact]
    public void L_host_pubblica_microfono_e_schermo_con_audio() {
        var jwt = new LiveKitJwt(_factory.CreateHostToken("visore-01", "stanza", "Visore A").Token);

        Assert.Equal(["microphone", "screen_share", "screen_share_audio"], jwt.PublishSources);
    }

    [Fact]
    public void L_operatore_pubblica_solo_il_microfono() {
        var jwt = new LiveKitJwt(_factory.CreateViewerToken("operatore", "stanza", "Operatore").Token);

        Assert.Equal(["microphone"], jwt.PublishSources);
    }

    [Fact]
    public void Il_token_vale_per_una_sola_stanza_e_identita() {
        var jwt = new LiveKitJwt(_factory.CreateViewerToken("operatore", "stanza", "Operatore").Token);

        Assert.True(jwt.RoomJoin);
        Assert.Equal("stanza", jwt.Room);
        Assert.Equal("operatore", jwt.Identity);
        Assert.Equal("Operatore", jwt.Name);
    }

    [Fact]
    public void Ai_client_arriva_l_url_pubblico() {
        var result = _factory.CreateHostToken("visore-01", "stanza", "Visore A");

        Assert.Equal("ws://livekit.public:7880", result.Url);
    }
}
