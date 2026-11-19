import React, { useCallback, useEffect, useState } from 'react';
import { UserCog, UserPlus, KeyRound, Trash2, Loader2 } from 'lucide-react';
import { UserSummary } from '../types/livekit';
import { UnauthorizedError, createUser, deleteUser, fetchUsers, resetUserPassword } from '../services/api';

interface UsersPanelProps {
  currentUserEmail: string;
  onUnauthorized: (message: string) => void;
}

// Gestione degli account operatore (solo Admin): elenco, creazione, cambio password, eliminazione
export const UsersPanel: React.FC<UsersPanelProps> = ({ currentUserEmail, onUnauthorized }) => {
  const [users, setUsers] = useState<UserSummary[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [isAdmin, setIsAdmin] = useState(false);
  const [isCreating, setIsCreating] = useState(false);

  // Esegue un'operazione mostrando l'errore nel pannello; una sessione scaduta riporta al login
  const run = useCallback(async (action: () => Promise<void>) => {
    setError(null);
    setNotice(null);
    try {
      await action();
    } catch (err: unknown) {
      if (err instanceof UnauthorizedError) {
        onUnauthorized(err.message);
        return;
      }
      setError(err instanceof Error ? err.message : 'Errore sconosciuto.');
    }
  }, [onUnauthorized]);

  const loadUsers = useCallback(() => run(async () => {
    setIsLoading(true);
    try {
      setUsers(await fetchUsers());
    } finally {
      setIsLoading(false);
    }
  }), [run]);

  useEffect(() => {
    loadUsers();
  }, [loadUsers]);

  const handleCreate = (e: React.FormEvent) => {
    e.preventDefault();
    setIsCreating(true);
    run(async () => {
      const created = await createUser({ email: email.trim(), password, isAdmin });
      setEmail('');
      setPassword('');
      setIsAdmin(false);
      setNotice(`Account ${created.email} creato.`);
      await loadUsers();
    }).finally(() => setIsCreating(false));
  };

  const handleResetPassword = (user: UserSummary) => {
    const newPassword = window.prompt(`Nuova password per ${user.email}`);
    if (!newPassword) return;
    run(async () => {
      await resetUserPassword(user.id, newPassword);
      setNotice(`Password di ${user.email} aggiornata. Le sessioni esistenti scadono entro un'ora.`);
      await loadUsers();
    });
  };

  const handleDelete = (user: UserSummary) => {
    if (!window.confirm(`Eliminare l'account ${user.email}?`)) return;
    run(async () => {
      await deleteUser(user.id);
      setNotice(`Account ${user.email} eliminato.`);
      await loadUsers();
    });
  };

  return (
    <main className="discord-stage users-stage">
      <header className="stage-header">
        <div className="stage-room-info">
          <UserCog size={20} className="stage-header-icon" />
          <span className="stage-room-name">Gestione utenti</span>
        </div>
      </header>

      <div className="users-content">
        <form className="users-create" onSubmit={handleCreate}>
          <h2 className="users-section-title">Nuovo account</h2>
          <div className="users-create-row">
            <input
              className="login-input"
              type="email"
              placeholder="Email"
              autoComplete="off"
              required
              value={email}
              onChange={(e) => setEmail(e.target.value)}
            />
            <input
              className="login-input"
              type="password"
              placeholder="Password"
              autoComplete="new-password"
              required
              value={password}
              onChange={(e) => setPassword(e.target.value)}
            />
            <label className="login-remember">
              <input type="checkbox" checked={isAdmin} onChange={(e) => setIsAdmin(e.target.checked)} />
              <span>Amministratore</span>
            </label>
            <button className="login-submit" type="submit" disabled={isCreating}>
              <UserPlus size={16} />
              <span>{isCreating ? 'Creazione…' : 'Crea'}</span>
            </button>
          </div>
          <p className="users-hint">
            Password: almeno 6 caratteri, con una maiuscola, una minuscola, un numero e un simbolo.
          </p>
        </form>

        {error && <p className="login-error users-message" role="alert">{error}</p>}
        {notice && <p className="users-notice users-message" role="status">{notice}</p>}

        <h2 className="users-section-title">Account ({users.length})</h2>
        {isLoading && users.length === 0 ? (
          <div className="users-loading"><Loader2 size={24} className="spinning" /></div>
        ) : (
          <div className="users-table-wrapper">
            <table className="users-table">
              <thead>
                <tr>
                  <th>Email</th>
                  <th>Ruolo</th>
                  <th>Stato</th>
                  <th aria-label="Azioni" />
                </tr>
              </thead>
              <tbody>
                {users.map((user) => {
                  const isSelf = user.email === currentUserEmail;
                  return (
                    <tr key={user.id}>
                      <td className="users-email" title={user.email}>{user.email}</td>
                      <td>{user.isAdmin ? 'Amministratore' : 'Operatore'}</td>
                      <td>{user.isLockedOut ? 'Bloccato' : 'Attivo'}</td>
                      <td className="users-actions">
                        <button
                          className="edit-profile-btn"
                          onClick={() => handleResetPassword(user)}
                          title="Imposta nuova password"
                          aria-label={`Imposta nuova password per ${user.email}`}
                        >
                          <KeyRound size={15} />
                        </button>
                        <button
                          className="edit-profile-btn users-delete-btn"
                          onClick={() => handleDelete(user)}
                          disabled={isSelf}
                          title={isSelf ? 'Non puoi eliminare il tuo account' : 'Elimina account'}
                          aria-label={`Elimina ${user.email}`}
                        >
                          <Trash2 size={15} />
                        </button>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </main>
  );
};
