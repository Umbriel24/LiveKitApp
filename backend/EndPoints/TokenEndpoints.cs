using System.Security.Claims;
using LiveKitApp.Backend.Services;

namespace LiveKitApp.Backend.EndPoints;

public static class TokenEndpoints {
    //Extension method di app.
    public static void MapTokenEndpoints(this IEndpointRouteBuilder app) {

        //Token viewer per un operatore loggato: identità e nome vengono dai claim, non dal client
        app.MapGet("/token", (string room, ClaimsPrincipal user, TokenFactory tokenFactory) => {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var name = user.Identity?.Name ?? userId;

            //LiveKit espelle il partecipante precedente con la stessa identity:
            //il suffisso permette allo stesso utente di entrare da più tab
            var identity = $"{userId}:{Guid.NewGuid().ToString("N")[..8]}";

            var viewerToken = tokenFactory.CreateViewerToken(identity, room, name);
            return Results.Ok(viewerToken);
        }).RequireAuthorization();
    }
}
