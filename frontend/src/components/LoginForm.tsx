import React, { useState } from 'react';
import { Radio, LogIn } from 'lucide-react';

interface LoginFormProps {
  onLogin: (email: string, password: string, remember: boolean) => Promise<void>;
  initialError?: string | null;
}

// Login degli operatori: gli account li crea l'admin, non c'è registrazione
export const LoginForm: React.FC<LoginFormProps> = ({ onLogin, initialError = null }) => {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [remember, setRemember] = useState(false);
  const [error, setError] = useState<string | null>(initialError);
  const [isSubmitting, setIsSubmitting] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsSubmitting(true);
    setError(null);
    try {
      await onLogin(email.trim(), password, remember);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Errore sconosciuto durante il login.');
      setIsSubmitting(false);
    }
  };

  return (
    <div className="login-screen">
      <form className="login-card" onSubmit={handleSubmit}>
        <div className="login-header">
          <Radio size={28} className="header-icon" />
          <h1 className="login-title">LiveKit Lobby</h1>
          <p className="login-subtitle">Accedi con l'account fornito dall'amministratore</p>
        </div>

        <label className="login-label" htmlFor="login-email">EMAIL</label>
        <input
          id="login-email"
          className="login-input"
          type="email"
          autoComplete="username"
          autoFocus
          required
          value={email}
          onChange={(e) => setEmail(e.target.value)}
        />

        <label className="login-label" htmlFor="login-password">PASSWORD</label>
        <input
          id="login-password"
          className="login-input"
          type="password"
          autoComplete="current-password"
          required
          value={password}
          onChange={(e) => setPassword(e.target.value)}
        />

        <label className="login-remember">
          <input
            type="checkbox"
            checked={remember}
            onChange={(e) => setRemember(e.target.checked)}
          />
          <span>Ricordami su questo dispositivo</span>
        </label>

        {error && <p className="login-error" role="alert">{error}</p>}

        <button className="login-submit" type="submit" disabled={isSubmitting}>
          <LogIn size={16} />
          <span>{isSubmitting ? 'Accesso…' : 'Accedi'}</span>
        </button>
      </form>
    </div>
  );
};
