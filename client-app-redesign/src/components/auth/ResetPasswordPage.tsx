import React, { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Loader2 } from 'lucide-react';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import { useToast } from '../../context/ToastContext';
import { useResetPassword } from '../../hooks/usePasswordReset';
import AuthShell from './AuthShell';

export default function ResetPasswordPage() {
  const { t } = useSettings();
  const { showToast } = useToast();
  const navigate = useNavigate();
  const { hasToken, submit, submitting, error } = useResetPassword((message) => {
    showToast(message);
    navigate(ROUTES.login, { replace: true });
  });
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    submit(password, confirm);
  };

  return (
    <AuthShell>
      <form onSubmit={handleSubmit} className="auth-form">
        <div className="auth-heading">
          <h1>{t('resetPasswordTitle')}</h1>
          <p>{t('resetPasswordText')}</p>
        </div>

        {hasToken && (
          <>
            <div className="auth-field">
              <label htmlFor="reset-password">{t('newPassword')}</label>
              <input
                id="reset-password"
                type="password"
                autoComplete="new-password"
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                className="auth-input-field"
              />
              <span className="auth-field-hint">{t('passwordHint')}</span>
            </div>
            <div className="auth-field">
              <label htmlFor="reset-password-confirm">{t('confirmNewPassword')}</label>
              <input
                id="reset-password-confirm"
                type="password"
                autoComplete="new-password"
                required
                value={confirm}
                onChange={(e) => setConfirm(e.target.value)}
                className="auth-input-field"
              />
            </div>
          </>
        )}

        {error && (
          <span className="auth-field-error" role="alert">
            {error}
          </span>
        )}

        {hasToken && (
          <button type="submit" className="auth-submit seller" disabled={submitting}>
            {submitting ? <Loader2 className="animate-spin" size={18} /> : t('updatePasswordBtn')}
          </button>
        )}

        <p className="auth-alt-action">
          <Link to={ROUTES.forgotPassword} className="auth-alt-link seller">
            {t('forgotPasswordLink')}
          </Link>
        </p>
      </form>
    </AuthShell>
  );
}
