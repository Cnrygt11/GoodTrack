import { useSettings } from '../../context/SettingsContext';
import { extractErrorMessage } from '../../utils/errorUtils';
import styles from './CreditHistory.module.css';

interface HistoryStateProps {
  isPending: boolean;
  error: unknown;
  onRetry: () => void;
}

/** Geçmiş tablolarının yükleniyor, hata ve boş durumları. */
export default function HistoryState({ isPending, error, onRetry }: HistoryStateProps) {
  const { language, t } = useSettings();

  if (isPending) {
    return (
      <div className={styles.state}>
        <div className="loading-spinner" />
      </div>
    );
  }

  if (error) {
    return (
      <div className={styles.state} role="alert">
        <p>{extractErrorMessage(error, language)}</p>
        <button type="button" className="btn-secondary" onClick={onRetry}>
          {t('historyRetry')}
        </button>
      </div>
    );
  }

  return (
    <div className={styles.state}>
      <p>{t('historyEmpty')}</p>
    </div>
  );
}
