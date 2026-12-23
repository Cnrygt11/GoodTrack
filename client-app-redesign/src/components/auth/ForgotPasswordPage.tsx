import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import { Loader2 } from 'lucide-react';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import { useForgotPassword } from '../../hooks/usePasswordReset';
import AuthShell from './AuthShell';

export default function ForgotPasswordPage() {
  const { t } = useSettings();
  const { submit, submitting, message, error } = useForgotPassword();
  const [email, setEmail] = useState('');

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (email.trim()) submit(email);
  };

  return (
    <AuthShell>
      <form onSubmit={handleSubmit} className="auth-form">
        <div className="auth-heading">
          <h1>{t('forgotPasswordTitle')}</h1>
          <p>{t('forgotPasswordText')}</p>
        </div>

        <div className="auth-field">
          <label htmlFor="forgot-email">{t('emailAddressLabel')}</label>
          <input
            id="forgot-email"
            type="email"
            autoComplete="email"
            required
            placeholder={t('emailAddressPlaceholder')}
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            className={`auth-input-field${error ? ' has-error' : ''}`}
          />
          {error && (
            <span className="auth-field-error" role="alert">
              {error}
            </span>
          )}
        </div>

        {message && (
          <p className="auth-notice" role="status">
            {message}
          </p>
        )}

        <button type="submit" className="auth-submit seller" disabled={submitting}>
          {submitting ? <Loader2 className="animate-spin" size={18} /> : t('forgotPasswordSubmit')}
        </button>

        <p className="auth-alt-action">
          <Link to={ROUTES.login} className="auth-alt-link seller">
            {t('backToLogin')}
          </Link>
        </p>
      </form>
    </AuthShell>
  );
}
