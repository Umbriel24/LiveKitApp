using System.Security.Claims;
using LiveKitApp.Backend.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LiveKitApp.Backend.EndPoints;

//Gestione degli account operatore: unico modo per crearli, dato che non esiste registrazione aperta
public static class AdminEndpoints {

    public static void MapAdminEndpoints(this IEndpointRouteBuilder app) {
        var users = app.MapGroup("/admin/users")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        users.MapGet("/", async (UserManager<IdentityUser> userManager) => {
            var all = await userManager.Users.OrderBy(u => u.Email).ToListAsync();
            var admins = (await userManager.GetUsersInRoleAsync(Roles.Admin)).Select(u => u.Id).ToHashSet();

            return TypedResults.Ok(all.Select(u => ToSummary(u, admins.Contains(u.Id))));
        });

        users.MapPost("/", async Task<Results<Created<UserSummary>, ValidationProblem, Conflict<ProblemDetails>>> (
            CreateUserRequest request, UserManager<IdentityUser> userManager) => {

            var email = request.Email.Trim();
            if (await userManager.FindByEmailAsync(email) is not null) {
                return TypedResults.Conflict(new ProblemDetails {
                    Status = StatusCodes.Status409Conflict,
                    Detail = $"Esiste già un account {email}"
                });
            }

            //UserName = email: il login cerca l'utente per UserName
            var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            var created = await userManager.CreateAsync(user, request.Password);
            if (!created.Succeeded) return ToValidationProblem(created);

            if (request.IsAdmin) {
                var role = await userManager.AddToRoleAsync(user, Roles.Admin);
                if (!role.Succeeded) return ToValidationProblem(role);
            }

            return TypedResults.Created($"/admin/users/{user.Id}", ToSummary(user, request.IsAdmin));
        });

        //Nuova password: cambia anche il security stamp, quindi i refresh token già emessi smettono di valere
        users.MapPut("/{id}/password", async Task<Results<NoContent, NotFound, ValidationProblem>> (
            string id, ResetPasswordRequest request, UserManager<IdentityUser> userManager) => {

            if (await userManager.FindByIdAsync(id) is not { } user) return TypedResults.NotFound();

            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var result = await userManager.ResetPasswordAsync(user, token, request.Password);
            if (!result.Succeeded) return ToValidationProblem(result);

            //Sblocca l'account se era in lockout per troppi tentativi
            await userManager.SetLockoutEndDateAsync(user, null);
            await userManager.ResetAccessFailedCountAsync(user);
            return TypedResults.NoContent();
        });

        users.MapDelete("/{id}", async Task<Results<NoContent, NotFound, BadRequest<ProblemDetails>>> (
            string id, ClaimsPrincipal caller, UserManager<IdentityUser> userManager) => {

            if (caller.FindFirstValue(ClaimTypes.NameIdentifier) == id) {
                return TypedResults.BadRequest(new ProblemDetails {
                    Status = StatusCodes.Status400BadRequest,
                    Detail = "Non puoi eliminare il tuo account"
                });
            }
            if (await userManager.FindByIdAsync(id) is not { } user) return TypedResults.NotFound();

            await userManager.DeleteAsync(user);
            return TypedResults.NoContent();
        });
    }

    private static UserSummary ToSummary(IdentityUser user, bool isAdmin) =>
        new(user.Id, user.Email ?? user.UserName ?? string.Empty, isAdmin,
            user.LockoutEnd is { } end && end > DateTimeOffset.UtcNow);

    //Errori di Identity (password debole, email non valida...) nel formato standard ValidationProblem
    private static ValidationProblem ToValidationProblem(IdentityResult result) =>
        TypedResults.ValidationProblem(
            result.Errors
                .GroupBy(e => e.Code)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
}
