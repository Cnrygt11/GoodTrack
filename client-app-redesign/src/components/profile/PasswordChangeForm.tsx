import { Key, Loader2, ShieldCheck } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { PasswordChangeState } from '../../hooks/usePasswordChange';
import PasswordInput from '../common/PasswordInput';

export default function PasswordChangeForm({ form }: { form: PasswordChangeState }) {
  const { t } = useSettings();
  const { values, change, isBusy } = form;
  const isVerifying = form.step === 'verify';

  return (
    <div className="card password-card">
      <div className="password-card-header">
        <div className="password-icon-box">
          {isVerifying ? <ShieldCheck size={24} /> : <Key size={24} />}
        </div>
        <div>
          <h2 className="password-card-title">{t('passwordChangeTitle')}</h2>
          <span className="password-card-subtitle">
            {t(isVerifying ? 'passwordStep1' : 'passwordStep2')}
          </span>
        </div>
      </div>

      <p className="password-card-desc">
        {t(isVerifying ? 'enterOldPassword' : 'enterNewPassword')}
      </p>

      <form onSubmit={form.submit} className="password-form">
        {isVerifying ? (
          <div className="form-group">
            <label htmlFor="current-password">{t('oldPassword')}</label>
            <PasswordInput
              id="current-password"
              autoComplete="current-password"
              required
              value={values.current}
              onChange={(e) => change({ current: e.target.value })}
            />
          </div>
        ) : (
          <>
            <div className="form-group">
              <label htmlFor="new-password">{t('newPassword')}</label>
              <PasswordInput
                id="new-password"
                autoComplete="new-password"
                aria-describedby="new-password-rule"
                required
                value={values.next}
                onChange={(e) => change({ next: e.target.value })}
              />
              <span id="new-password-rule" className="field-hint">
                {t('passwordHint')}
              </span>
            </div>
            <div className="form-group">
              <label htmlFor="confirm-password">{t('confirmNewPassword')}</label>
              <PasswordInput
                id="confirm-password"
                autoComplete="new-password"
                required
                value={values.confirmation}
                onChange={(e) => change({ confirmation: e.target.value })}
              />
            </div>
          </>
        )}

        <div className="password-actions">
          <button type="button" className="btn-secondary" onClick={form.cancel} disabled={isBusy}>
            {t('btnBackToProfile')}
          </button>
          <button type="submit" className="btn-primary" disabled={isBusy}>
            {isBusy && <Loader2 className="animate-spin" size={14} />}
            {t(isVerifying ? 'verifyOldPasswordBtn' : 'updatePasswordBtn')}
          </button>
        </div>
      </form>
    </div>
  );
}
