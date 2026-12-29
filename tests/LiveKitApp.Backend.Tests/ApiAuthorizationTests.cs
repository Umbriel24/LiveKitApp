using System.Net;
using System.Net.Http.Json;
using LiveKitApp.Backend.Contracts;

namespace LiveKitApp.Backend.Tests;

public class ApiAuthorizationTests(BackendFactory factory) : IClassFixture<BackendFactory> {

    [Theory]
    [InlineData("/rooms")]
    [InlineData("/token?room=stanza")]
    [InlineData("/auth/me")]
    [InlineData("/admin/users")]
    public async Task Senza_login_risponde_401(string path) {
        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Password_errata_risponde_401() {
        var response = await factory.CreateClient().PostAsJsonAsync("/auth/login",
            new { email = BackendFactory.AdminEmail, password = "Sbagliata1!" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Il_token_per_il_browser_permette_solo_il_microfono() {
        var client = await factory.CreateAdminClientAsync();

        var first = await client.GetFromJsonAsync<TokenResult>("/token?room=stanza");
        var second = await client.GetFromJsonAsync<TokenResult>("/token?room=stanza");

        var jwt = new LiveKitJwt(first!.Token);
        Assert.Equal("stanza", jwt.Room);
        Assert.Equal(BackendFactory.AdminEmail, jwt.Name);
        Assert.Equal(["microphone"], jwt.PublishSources);
        //Identity diversa a ogni richiesta: due tab dello stesso utente non si espellono a vicenda
        Assert.NotEqual(jwt.Identity, new LiveKitJwt(second!.Token).Identity);
    }

    [Fact]
    public async Task Solo_un_admin_gestisce_gli_account() {
        const string email = "operatore@example.com", password = "Operatore1!";
        var admin = await factory.CreateAdminClientAsync();

        var created = await admin.PostAsJsonAsync("/admin/users", new { email, password, isAdmin = false });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var users = await admin.GetFromJsonAsync<UserSummary[]>("/admin/users");
        Assert.Contains(users!, u => u.Email == email && !u.IsAdmin);

        var operatore = await factory.CreateLoggedInClientAsync(email, password);
        var forbidden = await operatore.GetAsync("/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Theory]
    [InlineData(BackendFactory.FrontendOrigin, true)]
    [InlineData("http://altro-sito.test", false)]
    public async Task Il_CORS_accetta_solo_il_frontend(string origin, bool allowed) {
        var request = new HttpRequestMessage(HttpMethod.Options, "/rooms");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");

        var response = await factory.CreateClient().SendAsync(request);

        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
