import { useState } from 'react';
import { Copy, Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { useAdminPasswordReset } from '../../hooks/useAdminPasswordReset';
import styles from './PasswordResetLinkCard.module.css';

export function PasswordResetLinkCard() {
  const { t } = useSettings();
  const { link, creating, error, create, copy } = useAdminPasswordReset();
  const [username, setUsername] = useState('');

  return (
    <section className="admin-table-container" aria-labelledby="reset-link-title">
      <div className="admin-table-header">
        <h2 id="reset-link-title">{t('adminResetTitle')}</h2>
      </div>
      <div className={styles.body}>
        <p>{t('adminResetText')}</p>
        <form
          className={styles.row}
          onSubmit={(event) => {
            event.preventDefault();
            create(username);
          }}
        >
          <input
            aria-label={t('columnUsername')}
            placeholder={t('columnUsername')}
            autoComplete="off"
            autoCapitalize="none"
            spellCheck={false}
            required
            value={username}
            disabled={creating}
            onChange={(event) => setUsername(event.target.value)}
          />
          <button type="submit" className="btn-primary" disabled={creating || !username.trim()}>
            {creating && <Loader2 size={16} className="animate-spin" />}
            {t('adminResetCreate')}
          </button>
        </form>

        {error && (
          <p role="alert" className={styles.error}>
            {error}
          </p>
        )}

        {link && (
          <div role="status">
            <p>
              {t('adminResetReady')
                .replace('{user}', link.username)
                .replace('{time}', link.validUntil)}
            </p>
            <div className={styles.row}>
              <input
                readOnly
                aria-label={t('adminResetTitle')}
                value={link.url}
                onFocus={(event) => event.target.select()}
              />
              <button type="button" className="btn-secondary" onClick={() => copy(link.url)}>
                <Copy size={16} />
                {t('adminResetCopy')}
              </button>
            </div>
          </div>
        )}
      </div>
    </section>
  );
}
