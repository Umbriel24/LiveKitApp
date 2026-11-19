import {
  AuthSession,
  CreateLobbyResponse,
  CreateUserRequest,
  LoginResponse,
  MeResponse,
  RoomDetails,
  TokenResponse,
  UserSummary,
} from '../types/livekit';

const API_BASE_URL = import.meta.env.VITE_API_URL || 'http://localhost:5250';

// Con "Ricordami" la sessione va in localStorage e resta valida finché il refresh token (14 giorni,
// rinnovato a ogni uso) non scade. Senza, va in sessionStorage e finisce alla chiusura della tab.
const SESSION_KEY = 'livekit_auth_session';

/** Errore lanciato quando la sessione non è più valida: l'App torna al login. */
export class UnauthorizedError extends Error {
  constructor() {
    super('Sessione scaduta: effettua di nuovo il login.');
    this.name = 'UnauthorizedError';
  }
}

// ---------- Sessione ----------

function readFrom(storage: () => Storage): AuthSession | null {
  try {
    const raw = storage().getItem(SESSION_KEY);
    return raw ? (JSON.parse(raw) as AuthSession) : null;
  } catch {
    return null;
  }
}

function removeFrom(storage: () => Storage): void {
  try {
    storage().removeItem(SESSION_KEY);
  } catch {
    // Storage non disponibile: niente da rimuovere
  }
}

// Ricorda in quale storage scrivere anche quando il token viene rinnovato
let rememberSession = readFrom(() => localStorage) !== null;
let memorySession: AuthSession | null = readFrom(() => localStorage) ?? readFrom(() => sessionStorage);

function writeSession(session: AuthSession | null): void {
  memorySession = session;
  removeFrom(() => localStorage);
  removeFrom(() => sessionStorage);
  if (!session) return;

  try {
    (rememberSession ? localStorage : sessionStorage).setItem(SESSION_KEY, JSON.stringify(session));
  } catch {
    // Storage non disponibile (es. navigazione privata restrittiva): la sessione resta solo in memoria
  }
}

function toSession(response: LoginResponse): AuthSession {
  return {
    accessToken: response.accessToken,
    refreshToken: response.refreshToken,
    // Margine di 30 s per rinnovare il token prima della scadenza reale
    expiresAt: Date.now() + (response.expiresIn - 30) * 1000,
  };
}

export function hasSession(): boolean {
  return memorySession !== null;
}

export function logout(): void {
  writeSession(null);
}

// ---------- Autenticazione ----------

/** POST /auth/login: in caso di successo salva la sessione (in localStorage se `remember`). */
export async function login(email: string, password: string, remember: boolean): Promise<void> {
  let response: Response;
  try {
    response = await fetch(`${API_BASE_URL}/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
      body: JSON.stringify({ email, password }),
    });
  } catch {
    // fetch fallisce senza risposta: backend spento, URL errato o certificato non accettato
    throw new Error(`Backend non raggiungibile (${API_BASE_URL})`);
  }

  if (response.status === 401) {
    const problem = await response.json().catch(() => null);
    throw new Error(problem?.detail ?? 'Credenziali non valide');
  }
  if (!response.ok) {
    throw new Error(`Errore durante il login: ${response.status} ${response.statusText}`);
  }

  rememberSession = remember;
  writeSession(toSession(await response.json()));
}

// Un solo refresh alla volta anche se più richieste scadono insieme (es. polling + click)
let refreshInFlight: Promise<boolean> | null = null;

async function refreshSession(): Promise<boolean> {
  const current = memorySession;
  if (!current) return false;

  refreshInFlight ??= (async () => {
    try {
      const response = await fetch(`${API_BASE_URL}/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
        body: JSON.stringify({ refreshToken: current.refreshToken }),
      });
      if (!response.ok) return false;
      writeSession(toSession(await response.json()));
      return true;
    } catch {
      return false;
    } finally {
      refreshInFlight = null;
    }
  })();

  return refreshInFlight;
}

/**
 * fetch con header Authorization. Rinnova il token se è scaduto (o se il server risponde 401)
 * e lancia UnauthorizedError quando non c'è più modo di recuperare la sessione.
 */
async function authFetch(path: string, init: RequestInit = {}): Promise<Response> {
  if (!memorySession) throw new UnauthorizedError();

  if (Date.now() >= memorySession.expiresAt && !(await refreshSession())) {
    logout();
    throw new UnauthorizedError();
  }

  const send = () => fetch(`${API_BASE_URL}${path}`, {
    ...init,
    headers: { ...init.headers, 'Authorization': `Bearer ${memorySession!.accessToken}` },
  });

  let response = await send();
  if (response.status === 401) {
    if (!(await refreshSession())) {
      logout();
      throw new UnauthorizedError();
    }
    response = await send();
    if (response.status === 401) {
      logout();
      throw new UnauthorizedError();
    }
  }
  return response;
}

/** GET /auth/me: utente collegato. */
export async function fetchMe(): Promise<MeResponse> {
  const response = await authFetch('/auth/me', { headers: { 'Accept': 'application/json' } });
  if (!response.ok) {
    throw new Error(`Errore durante il recupero dell'utente: ${response.status} ${response.statusText}`);
  }
  return response.json();
}

// ---------- Stanze ----------

/**
 * Recupera l'elenco delle stanze attive dal backend .NET (richiede login)
 */
export async function fetchRooms(): Promise<RoomDetails[]> {
  const response = await authFetch('/rooms', { headers: { 'Accept': 'application/json' } });

  if (!response.ok) {
    throw new Error(`Errore durante il recupero delle stanze: ${response.status} ${response.statusText}`);
  }

  return response.json();
}

/**
 * Richiede al backend un token LiveKit da viewer per una stanza (richiede login).
 * Identity e nome mostrato li decide il backend a partire dall'utente loggato.
 */
export async function fetchToken(room: string): Promise<TokenResponse> {
  const params = new URLSearchParams({ room });
  const response = await authFetch(`/token?${params.toString()}`, { headers: { 'Accept': 'application/json' } });

  if (!response.ok) {
    throw new Error(`Errore durante il recupero del token per ${room}: ${response.status} ${response.statusText}`);
  }

  return response.json();
}

/**
 * Crea una lobby come host (lo stesso flusso di Unity): il backend crea la stanza
 * e restituisce un token con permesso di condividere lo schermo. Endpoint aperto, come per il visore.
 */
export async function createLobby(userId: string, displayName: string): Promise<CreateLobbyResponse> {
  const response = await fetch(`${API_BASE_URL}/rooms`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      'Accept': 'application/json',
    },
    body: JSON.stringify({ userId, displayName }),
  });

  if (!response.ok) {
    throw new Error(`Errore durante la creazione della lobby: ${response.status} ${response.statusText}`);
  }

  return response.json();
}

// ---------- Amministrazione account (ruolo Admin) ----------

// Messaggio leggibile da un ProblemDetails / ValidationProblem di ASP.NET
async function problemMessage(response: Response, fallback: string): Promise<string> {
  const problem = await response.json().catch(() => null);
  if (problem?.errors) {
    return Object.values(problem.errors as Record<string, string[]>).flat().join(' ');
  }
  return problem?.detail ?? `${fallback}: ${response.status} ${response.statusText}`;
}

/** GET /admin/users */
export async function fetchUsers(): Promise<UserSummary[]> {
  const response = await authFetch('/admin/users', { headers: { 'Accept': 'application/json' } });
  if (!response.ok) throw new Error(await problemMessage(response, 'Errore durante il recupero degli utenti'));
  return response.json();
}

/** POST /admin/users */
export async function createUser(request: CreateUserRequest): Promise<UserSummary> {
  const response = await authFetch('/admin/users', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
    body: JSON.stringify(request),
  });
  if (!response.ok) throw new Error(await problemMessage(response, 'Errore durante la creazione dell\'utente'));
  return response.json();
}

/** PUT /admin/users/{id}/password */
export async function resetUserPassword(id: string, password: string): Promise<void> {
  const response = await authFetch(`/admin/users/${encodeURIComponent(id)}/password`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ password }),
  });
  if (!response.ok) throw new Error(await problemMessage(response, 'Errore durante il cambio password'));
}

/** DELETE /admin/users/{id} */
export async function deleteUser(id: string): Promise<void> {
  const response = await authFetch(`/admin/users/${encodeURIComponent(id)}`, { method: 'DELETE' });
  if (!response.ok) throw new Error(await problemMessage(response, 'Errore durante l\'eliminazione dell\'utente'));
}
