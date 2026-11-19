using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LiveKitApp.Backend.Database;

//All'avvio: applica le migration e crea l'account admin indicato in configurazione
//(Seed:AdminEmail / Seed:AdminPassword). Non c'è registrazione aperta.
public static class IdentitySeeder {

    public static async Task SeedAsync(IServiceProvider services) {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(IdentitySeeder));

        var db = provider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        var config = provider.GetRequiredService<IConfiguration>();
        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) {
            logger.LogWarning("Seed:AdminEmail o Seed:AdminPassword non impostati: nessun account creato");
            return;
        }

        var userManager = provider.GetRequiredService<UserManager<IdentityUser>>();
        if (await userManager.FindByEmailAsync(email) is not null) return;

        //UserName = email: il login (PasswordSignInAsync) cerca l'utente per UserName
        var admin = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        var result = await userManager.CreateAsync(admin, password);

        //Un seed non valido non deve fermare il backend: POST /rooms (visore) deve restare disponibile
        if (!result.Succeeded) {
            var errors = string.Join(" ", result.Errors.Select(e => e.Description));
            logger.LogError("Creazione dell'account admin {Email} fallita: {Errors}", email, errors);
            return;
        }
        logger.LogInformation("Account admin {Email} creato", email);
    }
}
