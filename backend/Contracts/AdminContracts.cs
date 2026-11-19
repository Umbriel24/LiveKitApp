namespace LiveKitApp.Backend.Contracts;

//Gestione degli account operatore (solo ruolo Admin)
public record UserSummary(string Id, string Email, bool IsAdmin, bool IsLockedOut);

public record CreateUserRequest(string Email, string Password, bool IsAdmin);

public record ResetPasswordRequest(string Password);
