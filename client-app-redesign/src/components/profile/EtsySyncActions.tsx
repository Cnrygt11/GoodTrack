import { Loader2, RefreshCw, Sparkles } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type useEtsyIntegration from '../../hooks/useEtsyIntegration';
import styles from './EtsyIntegration.module.css';

interface EtsySyncActionsProps {
  etsy: ReturnType<typeof useEtsyIntegration>;
}

/** Kataloğu ve siparişleri beklemeden eşitleyen düğmeler. */
export default function EtsySyncActions({ etsy }: EtsySyncActionsProps) {
  const { t } = useSettings();
  const isBusy = etsy.busyTask !== null;

  return (
    <div className={styles.syncGrid}>
      <section className={styles.card}>
        <h4>{t('etsySyncCatalogTitle')}</h4>
        <p>{t('etsyCatalogAuto')}</p>
        <button
          type="button"
          className={`btn-primary ${styles.wide}`}
          disabled={isBusy}
          onClick={etsy.syncListings}
        >
          {etsy.busyTask === 'listings' ? (
            <Loader2 className="animate-spin" size={14} />
          ) : (
            <Sparkles size={14} />
          )}
          {t('etsySyncCatalogBtn')}
        </button>
      </section>

      <section className={styles.card}>
        <h4>{t('etsySyncOrdersTitle')}</h4>
        <p>{t('etsyOrdersScope')}</p>
        <button
          type="button"
          className={`btn-secondary ${styles.wide}`}
          disabled={isBusy}
          onClick={etsy.syncOrders}
        >
          {etsy.busyTask === 'orders' ? (
            <Loader2 className="animate-spin" size={14} />
          ) : (
            <RefreshCw size={14} />
          )}
          {t('etsySyncOrdersBtn')}
        </button>
        <button
          type="button"
          className={styles.olderOrders}
          disabled={isBusy}
          onClick={etsy.importOlderOrders}
        >
          {t('etsyOlderAction')}
        </button>
      </section>
    </div>
  );
}
