import { Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useServerWaking from '../../hooks/useServerWaking';
import styles from './ServerWakeNotice.module.css';

/** Sunucu uyanırken istekler bekler; kullanıcı uygulamayı bozuk sanmasın. */
export default function ServerWakeNotice() {
  const { t } = useSettings();
  const isWaking = useServerWaking();

  if (!isWaking) return null;

  return (
    <div className={styles.notice} role="status">
      <Loader2 size={16} className="animate-spin" aria-hidden="true" />
      {t('serverWaking')}
    </div>
  );
}
