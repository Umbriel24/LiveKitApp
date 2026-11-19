namespace LiveKitApp.Backend.Contracts;

//Utente browser autenticato, letto dai claim del token
public record MeResponse(string Email, string Name, bool IsAdmin);
