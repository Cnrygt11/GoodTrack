import { CloudOff, Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { DataState } from '../../utils/dataState';
import { extractErrorMessage } from '../../utils/errorUtils';
import styles from './DataStatus.module.css';

interface DataStatusProps {
  state: DataState;
  children: React.ReactNode;
}

/** Veri gelene kadar içeriği göstermez; böylece "kayıt yok" yazısı yalnız gerçekten kayıt yokken çıkar. */
export default function DataStatus({ state, children }: DataStatusProps) {
  const { language, t } = useSettings();

  if (state.isLoading) {
    return (
      <div className={styles.status} role="status">
        <Loader2 size={28} className="animate-spin" />
        <span>{t('loadingText')}</span>
      </div>
    );
  }
  if (state.error) {
    return (
      <div className={styles.status} role="alert">
        <CloudOff size={28} />
        <span>{extractErrorMessage(state.error, language)}</span>
        <button type="button" className="btn-secondary" onClick={state.retry}>
          {t('btnTryAgain')}
        </button>
      </div>
    );
  }
  return <>{children}</>;
}
