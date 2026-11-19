using System.Security.Claims;
using LiveKitApp.Backend.Contracts;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.Extensions.Options;

namespace LiveKitApp.Backend.EndPoints;

//Login degli operatori dal browser.
//Non si usa MapIdentityApi perché esporrebbe anche /register: gli account li crea solo l'admin.
public static class AuthEndpoints {

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app) {
        var auth = app.MapGroup("/auth");

        //Risponde con { tokenType, accessToken, expiresIn, refreshToken }:
        //il JSON lo scrive direttamente l'handler del bearer token durante il SignIn
        auth.MapPost("/login", async Task<Results<EmptyHttpResult, ProblemHttpResult>> (
            LoginRequest request, SignInManager<IdentityUser> signInManager) => {

            signInManager.AuthenticationScheme = IdentityConstants.BearerScheme;
            var result = await signInManager.PasswordSignInAsync(
                request.Email, request.Password, isPersistent: false, lockoutOnFailure: true);

            if (!result.Succeeded) {
                var detail = result.IsLockedOut ? "Account bloccato temporaneamente" : "Credenziali non valide";
                return TypedResults.Problem(detail, statusCode: StatusCodes.Status401Unauthorized);
            }
            return TypedResults.Empty;
        });

        //Scambia un refresh token valido con un nuovo access token
        auth.MapPost("/refresh", async Task<Results<SignInHttpResult, ChallengeHttpResult>> (
            RefreshRequest request,
            SignInManager<IdentityUser> signInManager,
            IOptionsMonitor<BearerTokenOptions> bearerOptions) => {

            var protector = bearerOptions.Get(IdentityConstants.BearerScheme).RefreshTokenProtector;
            var ticket = protector.Unprotect(request.RefreshToken);

            if (ticket?.Properties.ExpiresUtc is not { } expiresUtc
                || DateTimeOffset.UtcNow >= expiresUtc
                || await signInManager.ValidateSecurityStampAsync(ticket.Principal) is not { } user) {
                return TypedResults.Challenge();
            }

            var principal = await signInManager.CreateUserPrincipalAsync(user);
            return TypedResults.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
        });

        //Chi sono: serve al frontend per mostrare l'utente collegato
        auth.MapGet("/me", (ClaimsPrincipal user) => {
            var name = user.Identity?.Name ?? string.Empty;
            var email = user.FindFirstValue(ClaimTypes.Email) ?? name;
            return TypedResults.Ok(new MeResponse(email, name, user.IsInRole(Roles.Admin)));
        }).RequireAuthorization();
    }
}
