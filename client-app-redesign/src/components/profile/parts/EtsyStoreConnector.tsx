import React from 'react';
import { PlusCircle, Loader2, Store } from 'lucide-react';
import { useSettings } from '../../../context/SettingsContext';
import styles from '../EtsyIntegration.module.css';

interface EtsyStoreConnectorProps {
  connectLoading: boolean;
  handleConnect: (e: React.FormEvent) => Promise<void>;
}

export function EtsyStoreConnector({ connectLoading, handleConnect }: EtsyStoreConnectorProps) {
  const { t } = useSettings();
  return (
    <div className={styles.card}>
      <h4 className={styles.cardTitle}>
        <PlusCircle size={18} style={{ color: '#F1641E' }} />
        {t('etsyConnectTitle')}
      </h4>
      <div>
        <p className={styles.cardDescription}>{t('etsyConnectText')}</p>

        <form onSubmit={handleConnect} className={styles.formActions}>
          <button 
            type="submit" 
            className={`btn-primary ${styles.etsyButton}`} 
            disabled={connectLoading}
          >
            {connectLoading ? <Loader2 className="animate-spin" size={14} /> : <Store size={14} />}
            {t('etsyConnectBtn')}
          </button>
        </form>
      </div>
    </div>
  );
}
