export interface RoomDetails {
  sid: string;
  name: string;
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
}

// Risposta di POST /rooms (CreateLobbyResponse nel backend)
export interface CreateLobbyResponse {
  roomName: string;
  connection: TokenResponse;
}
