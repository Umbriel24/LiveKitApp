using System.Net.Http.Headers;
using System.Net.Http.Json;
using LiveKitApp.Backend.Database;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LiveKitApp.Backend.Tests;

//Avvia il backend reale in memoria, con SQLite al posto di SQL Server. LiveKit non è necessario.
public class BackendFactory : WebApplicationFactory<Program> {
    public const string AdminEmail = "admin@example.com";
    public const string AdminPassword = "Password1!";
    public const string FrontendOrigin = "http://frontend.test";

    //Il database in memoria esiste finché la connessione resta aperta
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public BackendFactory() {
        _connection.Open();
        using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        db.Database.EnsureCreated();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) {
        builder.UseEnvironment("Development");
        builder.UseSetting("DatabasePassword", "non-usata");
        builder.UseSetting("Database:MigrateOnStartup", "false");   //le migration sono per SQL Server
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Cors:AllowedOrigins:0", FrontendOrigin);

        builder.ConfigureServices(services => {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public async Task<HttpClient> CreateLoggedInClientAsync(string email, string password) {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();

        var session = await response.Content.ReadFromJsonAsync<AccessTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }

    public Task<HttpClient> CreateAdminClientAsync() => CreateLoggedInClientAsync(AdminEmail, AdminPassword);

    protected override void Dispose(bool disposing) {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}
