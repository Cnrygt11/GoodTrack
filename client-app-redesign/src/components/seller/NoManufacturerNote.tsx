import { Link } from 'react-router-dom';
import { Users } from 'lucide-react';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import { useConnectionsQuery } from '../../hooks/useConnectionsData';
import styles from './NoManufacturerNote.module.css';

/** Sipariş yalnız bağlı üreticiye gönderilebilir; henüz üretici yoksa ilk adımı gösterir. */
export default function NoManufacturerNote() {
  const { connections, state } = useConnectionsQuery();
  const { t } = useSettings();

  if (state.isLoading || state.error || connections.length > 0) return null;

  return (
    <div className={styles.note} role="note">
      <Users size={18} aria-hidden="true" />
      <p>{t('noManufacturerYet')}</p>
      <Link to={ROUTES.sellerConnections} className="btn-secondary">
        {t('addNewManufacturer')}
      </Link>
    </div>
  );
}
