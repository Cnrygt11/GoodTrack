import { useEffect, useRef, useState } from 'react';
import { Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { AdminUser } from '../../types/api';
import styles from './AdminDashboardPage.module.css';

interface Props {
  user: AdminUser;
  busy: boolean;
  error: { amount: number; message: string } | null;
  onSubmit: (amount: number) => void;
  onCancel: () => void;
}

// UserCredit.Credits is stored as a signed 32-bit integer.
const MAX_BALANCE = 2_147_483_647;

export function CreditGrantDialog({ user, busy, error, onSubmit, onCancel }: Props) {
  const { t, language } = useSettings();
  const dialog = useRef<HTMLDialogElement>(null);
  const [value, setValue] = useState('');
  const balance = user.credits ?? 0;
  const amount = Number(value);
  const validAmount = /^\d+$/.test(value) && amount > 0;
  const tooLarge = amount > MAX_BALANCE - balance;
  const valid = validAmount && !tooLarge;
  const validation = !value || valid ? null : t(tooLarge ? 'grantLimit' : 'grantInvalid');
  const message = validation ?? (amount === error?.amount ? error.message : null);

  useEffect(() => {
    const element = dialog.current!;
    element.showModal();
    return () => element.close();
  }, []);

  return (
    <dialog
      ref={dialog}
      className={styles.grantDialog}
      aria-labelledby="grant-title"
      onCancel={(event) => {
        event.preventDefault();
        if (!busy) onCancel();
      }}
    >
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (valid && !busy) onSubmit(amount);
        }}
      >
        <h2 id="grant-title">{t('grantCredits')}</h2>
        <p>
          <strong>{user.username}</strong> ·{' '}
          {t('adminBalance').replace('{count}', balance.toLocaleString(language))}
        </p>
        <label htmlFor="grant-amount">{t('grantAmount')}</label>
        <input
          id="grant-amount"
          inputMode="numeric"
          autoComplete="off"
          value={value}
          disabled={busy}
          aria-invalid={!!validation}
          aria-describedby="grant-result"
          onChange={(event) => setValue(event.target.value)}
        />
        <output id="grant-result" htmlFor="grant-amount">
          {t('grantPreview')}{' '}
          <strong>{valid ? (balance + amount).toLocaleString(language) : '—'}</strong>
        </output>
        {message && <p role="alert">{message}</p>}
        <div className="modal-actions">
          <button type="button" className="btn-secondary" disabled={busy} onClick={onCancel}>
            {t('cancelDefaultBtn')}
          </button>
          <button type="submit" className="btn-primary" disabled={!valid || busy}>
            {busy && <Loader2 size={16} className="animate-spin" />}
            {t('grantCredits')}
          </button>
        </div>
      </form>
    </dialog>
  );
}
