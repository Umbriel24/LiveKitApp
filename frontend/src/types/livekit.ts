export interface RoomDetails {
  sid: string;
  /** Nome univoco della stanza (GUID), usato per connettersi */
  name: string;
  /** Nome mostrato, scelto da chi ha creato la stanza */
  displayName: string;
  numParticipant: number;
}

export interface TokenResponse {
  token: string;
  url: string;
}

// Risposta di POST /auth/login e /auth/refresh (formato standard di ASP.NET Identity)
export interface LoginResponse {
  tokenType: string;
  accessToken: string;
  expiresIn: number; // secondi
  refreshToken: string;
}

// Sessione salvata lato browser
export interface AuthSession {
  accessToken: string;
  refreshToken: string;
  expiresAt: number; // epoch ms
}

// Risposta di GET /auth/me
export interface MeResponse {
  email: string;
  name: string;
  isAdmin: boolean;
}

// Gestione account (GET/POST /admin/users)
export interface UserSummary {
  id: string;
  email: string;
  isAdmin: boolean;
  isLockedOut: boolean;
}

export interface CreateUserRequest {
  email: string;
  password: string;
  isAdmin: boolean;
}

// Risposta di POST /rooms (CreateLobbyResponse nel backend)
export interface CreateLobbyResponse {
  roomName: string;
  connection: TokenResponse;
}
