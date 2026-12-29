import { useState, useEffect, useCallback } from 'react';
import { Sidebar } from './components/Sidebar';
import { RoomStage } from './components/RoomStage';
import { LoginForm } from './components/LoginForm';
import { UsersPanel } from './components/UsersPanel';
import { MeResponse, RoomDetails, TokenResponse } from './types/livekit';
import {
  UnauthorizedError,
  createLobby,
  fetchMe,
  fetchRooms,
  fetchToken,
  hasSession,
  login,
  logout,
} from './services/api';

// Identity usata solo per "Crea lobby (host)", che simula il visore Unity (endpoint senza login).
// Deve essere univoca nella stanza: generata a ogni caricamento, quindi ogni tab ha la sua.
// crypto.randomUUID() esiste solo in contesti sicuri (HTTPS o localhost): fallback su getRandomValues.
function generateParticipantId(): string {
  if (typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

const PARTICIPANT_ID = generateParticipantId();

type AuthState =
  | { status: 'checking' }
  | { status: 'anonymous'; message: string | null }
  | { status: 'authenticated'; user: MeResponse };

export function App() {
  const [auth, setAuth] = useState<AuthState>(() =>
    hasSession() ? { status: 'checking' } : { status: 'anonymous', message: null });
  const [rooms, setRooms] = useState<RoomDetails[]>([]);
  const [isLoadingRooms, setIsLoadingRooms] = useState<boolean>(false);
  const [selectedRoom, setSelectedRoom] = useState<string | null>(null);
  const [connectionDetails, setConnectionDetails] = useState<TokenResponse | null>(null);
  const [isConnecting, setIsConnecting] = useState<boolean>(false);
  const [connectionError, setConnectionError] = useState<string | null>(null);
  const [isCreatingLobby, setIsCreatingLobby] = useState<boolean>(false);
  // Area principale: stanza selezionata oppure gestione utenti (solo Admin)
  const [view, setView] = useState<'rooms' | 'users'>('rooms');

  const isAuthenticated = auth.status === 'authenticated';

  // Torna al login azzerando lo stato della stanza
  const resetToLogin = useCallback((message: string | null) => {
    logout();
    setRooms([]);
    setSelectedRoom(null);
    setConnectionDetails(null);
    setConnectionError(null);
    setIsConnecting(false);
    setView('rooms');
    setAuth({ status: 'anonymous', message });
  }, []);

  // Sessione salvata da un caricamento precedente: verifica che sia ancora valida
  useEffect(() => {
    if (auth.status !== 'checking') return;
    fetchMe()
      .then((user) => setAuth({ status: 'authenticated', user }))
      .catch((err) => resetToLogin(err instanceof UnauthorizedError ? err.message : null));
  }, [auth.status, resetToLogin]);

  const handleLogin = async (email: string, password: string, remember: boolean) => {
    await login(email, password, remember);
    const user = await fetchMe();
    setAuth({ status: 'authenticated', user });
  };

  // Caricamento stanze dal backend
  const loadRooms = useCallback(async (manual = false) => {
    if (manual) {
      setIsLoadingRooms(true);
    }
    try {
      const data = await fetchRooms();
      setRooms(data);
    } catch (err) {
      if (err instanceof UnauthorizedError) {
        resetToLogin(err.message);
        return;
      }
      console.warn('Impossibile recuperare l\'elenco delle stanze:', err);
    } finally {
      if (manual) {
        setIsLoadingRooms(false);
      }
    }
  }, [resetToLogin]);

  // Polling automatico ogni 5 secondi, solo da loggati
  useEffect(() => {
    if (!isAuthenticated) return;
    loadRooms(true);
    const intervalId = window.setInterval(() => {
      loadRooms(false);
    }, 5000);

    return () => {
      window.clearInterval(intervalId);
    };
  }, [isAuthenticated, loadRooms]);

  // Gestione selezione stanza
  const handleSelectRoom = async (roomName: string) => {
    setView('rooms');
    if (selectedRoom === roomName && connectionDetails) {
      // Già connesso a questa stanza
      return;
    }

    setSelectedRoom(roomName);
    setIsConnecting(true);
    setConnectionError(null);
    setConnectionDetails(null);

    try {
      const tokenData = await fetchToken(roomName);
      setConnectionDetails(tokenData);
    } catch (err: unknown) {
      if (err instanceof UnauthorizedError) {
        resetToLogin(err.message);
        return;
      }
      const message = err instanceof Error ? err.message : 'Errore sconosciuto durante la connessione.';
      setConnectionError(message);
    } finally {
      setIsConnecting(false);
    }
  };

  // Creazione lobby come host (stesso flusso di Unity): il token restituito permette lo screen share
  const handleCreateLobby = async () => {
    if (auth.status !== 'authenticated') return;
    setView('rooms');
    setIsCreatingLobby(true);
    setConnectionError(null);
    setConnectionDetails(null);

    try {
      const lobby = await createLobby(PARTICIPANT_ID, auth.user.name);
      setSelectedRoom(lobby.roomName);
      setConnectionDetails(lobby.connection);
      loadRooms(false);
    } catch (err: unknown) {
      const message = err instanceof Error ? err.message : 'Errore sconosciuto durante la creazione della lobby.';
      setSelectedRoom('nuova lobby');
      setConnectionError(message);
    } finally {
      setIsCreatingLobby(false);
    }
  };

  // Disconnessione
  const handleDisconnect = () => {
    setSelectedRoom(null);
    setConnectionDetails(null);
    setConnectionError(null);
    setIsConnecting(false);
    // Rinfresca subito le stanze
    loadRooms(false);
  };

  // Finché la stanza non è nell'elenco (es. appena creata) si mostra il suo nome tecnico
  const selectedRoomLabel = rooms.find((room) => room.name === selectedRoom)?.displayName ?? selectedRoom;

  if (auth.status === 'checking') {
    return <div className="login-screen" aria-busy="true" />;
  }

  if (auth.status === 'anonymous') {
    return <LoginForm onLogin={handleLogin} initialError={auth.message} />;
  }

  return (
    <div className="discord-app-layout">
      <Sidebar
        rooms={rooms}
        isLoading={isLoadingRooms}
        selectedRoom={selectedRoom}
        userName={auth.user.name}
        isAdmin={auth.user.isAdmin}
        isUsersViewActive={view === 'users'}
        onOpenUsers={() => setView('users')}
        onSelectRoom={handleSelectRoom}
        onRefresh={() => loadRooms(true)}
        onLogout={() => resetToLogin(null)}
        onCreateLobby={handleCreateLobby}
        isCreatingLobby={isCreatingLobby}
      />
      {view === 'users' && auth.user.isAdmin ? (
        <UsersPanel currentUserEmail={auth.user.email} onUnauthorized={resetToLogin} />
      ) : (
        <RoomStage
          selectedRoom={selectedRoom}
          roomLabel={selectedRoomLabel}
          connectionDetails={connectionDetails}
          isConnecting={isConnecting}
          error={connectionError}
          onDisconnect={handleDisconnect}
        />
      )}
    </div>
  );
}

export default App;
