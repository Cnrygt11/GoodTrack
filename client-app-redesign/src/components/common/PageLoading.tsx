import { Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import styles from './DataStatus.module.css';

/** İçerik veya sayfa beklenirken gösterilen durum. */
export default function PageLoading() {
  const { t } = useSettings();
  return (
    <div className={styles.status} role="status">
      <Loader2 size={28} className="animate-spin" />
      <span>{t('loadingText')}</span>
    </div>
  );
}
