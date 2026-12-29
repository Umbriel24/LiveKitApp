using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LiveKitApp.Backend.Database;

//All'avvio: applica le migration, crea il ruolo Admin e l'account admin indicato in configurazione
//(Seed:AdminEmail / Seed:AdminPassword). Gli altri account li crea l'admin da /admin/users.
public static class IdentitySeeder {

    public static async Task SeedAsync(IServiceProvider services) {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(IdentitySeeder));

        var config = provider.GetRequiredService<IConfiguration>();

        //Disattivabile quando lo schema è gestito altrove (deploy con migration separate, test)
        if (config.GetValue("Database:MigrateOnStartup", defaultValue: true)) {
            await provider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }

        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(Roles.Admin)) {
            await roleManager.CreateAsync(new IdentityRole(Roles.Admin));
        }

        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) {
            logger.LogWarning("Seed:AdminEmail o Seed:AdminPassword non impostati: nessun account creato");
            return;
        }

        var userManager = provider.GetRequiredService<UserManager<IdentityUser>>();
        var admin = await userManager.FindByEmailAsync(email);

        if (admin is null) {
            //UserName = email: il login (PasswordSignInAsync) cerca l'utente per UserName
            admin = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            var result = await userManager.CreateAsync(admin, password);

            //Un seed non valido non deve fermare il backend: POST /rooms (visore) deve restare disponibile
            if (!result.Succeeded) {
                var errors = string.Join(" ", result.Errors.Select(e => e.Description));
                logger.LogError("Creazione dell'account admin {Email} fallita: {Errors}", email, errors);
                return;
            }
            logger.LogInformation("Account admin {Email} creato", email);
        }

        //Anche un account creato prima dell'introduzione dei ruoli diventa Admin
        if (!await userManager.IsInRoleAsync(admin, Roles.Admin)) {
            await userManager.AddToRoleAsync(admin, Roles.Admin);
        }
    }
}
