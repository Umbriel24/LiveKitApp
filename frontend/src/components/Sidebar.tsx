import React from 'react';
import { RefreshCw, Users, Hash, Volume2, User, LogOut, Radio, MonitorUp, UserCog } from 'lucide-react';
import { RoomDetails } from '../types/livekit';

interface SidebarProps {
  rooms: RoomDetails[];
  isLoading: boolean;
  selectedRoom: string | null;
  userName: string;
  isAdmin: boolean;
  isUsersViewActive: boolean;
  onOpenUsers: () => void;
  onSelectRoom: (roomName: string) => void;
  onRefresh: () => void;
  onLogout: () => void;
  onCreateLobby: () => void;
  isCreatingLobby: boolean;
}

export const Sidebar: React.FC<SidebarProps> = ({
  rooms,
  isLoading,
  selectedRoom,
  userName,
  isAdmin,
  isUsersViewActive,
  onOpenUsers,
  onSelectRoom,
  onRefresh,
  onLogout,
  onCreateLobby,
  isCreatingLobby,
}) => {
  return (
    <aside className="discord-sidebar">
      {/* Header Lobby */}
      <div className="sidebar-header">
        <div className="header-title-container">
          <Radio size={20} className="header-icon" />
          <h1 className="header-title">LiveKit Lobby</h1>
        </div>
        <button
          className={`refresh-btn ${isLoading ? 'spinning' : ''}`}
          onClick={onRefresh}
          title="Aggiorna lista stanze"
          aria-label="Aggiorna lista stanze"
          disabled={isLoading}
        >
          <RefreshCw size={17} />
        </button>
      </div>

      {/* Crea una lobby come host: simula il client Unity (POST /rooms, token con screen_share) */}
      <div className="create-lobby-container">
        <button
          className="create-lobby-btn"
          onClick={onCreateLobby}
          disabled={isCreatingLobby}
          title="Crea una lobby e condividi lo schermo (simula Unity)"
        >
          <MonitorUp size={16} />
          <span>{isCreatingLobby ? 'Creazione…' : 'Crea lobby (host)'}</span>
        </button>
      </div>

      {/* Gestione account: visibile solo agli Admin */}
      {isAdmin && (
        <div className="admin-nav">
          <button
            className={`channel-item ${isUsersViewActive ? 'active' : ''}`}
            onClick={onOpenUsers}
          >
            <div className="channel-info">
              <UserCog size={18} className="channel-icon" />
              <span className="channel-name">Gestione utenti</span>
            </div>
          </button>
        </div>
      )}

      {/* Sezione Stanze / Canali */}
      <div className="channels-section">
        <div className="channels-header">
          <span className="channels-label">STANZE ATTIVE ({rooms.length})</span>
        </div>

        <div className="channels-list">
          {rooms.length === 0 ? (
            <div className="empty-rooms">
              <p className="empty-title">Nessuna stanza attiva al momento</p>
              <p className="empty-subtitle">
                Le stanze vengono create automaticamente quando un client Unity o server avvia lo streaming.
              </p>
            </div>
          ) : (
            rooms.map((room) => {
              const isSelected = selectedRoom === room.name;
              return (
                <button
                  key={room.sid || room.name}
                  className={`channel-item ${isSelected ? 'active' : ''}`}
                  onClick={() => onSelectRoom(room.name)}
                >
                  <div className="channel-info">
                    {room.numParticipant > 0 ? (
                      <Volume2 size={18} className="channel-icon active-speaker" />
                    ) : (
                      <Hash size={18} className="channel-icon" />
                    )}
                    <span className="channel-name" title={room.name}>
                      {room.displayName}
                    </span>
                  </div>

                  <div className="participants-badge" title={`${room.numParticipant} partecipanti connessi`}>
                    <Users size={13} />
                    <span>{room.numParticipant}</span>
                  </div>
                </button>
              );
            })
          )}
        </div>
      </div>

      {/* Pannello Profilo Utente in fondo */}
      <div className="user-profile-panel">
        <div className="user-avatar">
          <User size={20} />
          <div className="online-status-dot" title="Online" />
        </div>

        {/* Il nome mostrato nelle stanze arriva dal login (backend), non è modificabile qui */}
        <div className="user-details">
          <div className="user-identity-display" title={userName}>
            <span className="username">{userName}</span>
            <span className="user-tag">{isAdmin ? '#admin' : '#operatore'}</span>
          </div>
        </div>

        <button
          className="edit-profile-btn"
          onClick={onLogout}
          title="Esci"
          aria-label="Esci"
        >
          <LogOut size={15} />
        </button>
      </div>
    </aside>
  );
};
