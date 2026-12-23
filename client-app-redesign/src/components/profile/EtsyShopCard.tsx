import { AlertTriangle, CheckCircle2, RefreshCw } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { EtsyConnectionInfo } from '../../types/api';
import styles from './EtsyIntegration.module.css';

interface EtsyShopCardProps {
  shop: EtsyConnectionInfo;
  isBusy: boolean;
  ordersArriveAutomatically: boolean;
  /** Free planda mağaza yeniden bağlanamaz; verilmezse düğme görünmez. */
  onReconnect?: () => void;
  onDisconnect: (shopId: string) => void;
}

/** Bağlı mağaza. Etsy izni düştüyse sipariş gelmez; bu durum "bağlı" gibi gösterilmez. */
export default function EtsyShopCard({
  shop,
  isBusy,
  ordersArriveAutomatically,
  onReconnect,
  onDisconnect,
}: EtsyShopCardProps) {
  const { t } = useSettings();
  const note = shop.isActive
    ? ordersArriveAutomatically && t('etsyWebhookReady')
    : t('etsyShopBrokenText');

  return (
    <section className={`${styles.shop} ${shop.isActive ? '' : styles.broken}`}>
      <div>
        <h4>
          {shop.isActive ? (
            <CheckCircle2 size={16} aria-hidden="true" />
          ) : (
            <AlertTriangle size={16} aria-hidden="true" />
          )}
          {t(shop.isActive ? 'etsyShopConnected' : 'etsyShopBroken').replace(
            '{shop}',
            shop.shopName,
          )}
        </h4>
        <small>
          {t('etsyShopId')}: {shop.shopId}
        </small>
      </div>
      <div className={styles.shopActions}>
        {!shop.isActive && onReconnect && (
          <button type="button" className="btn-primary" disabled={isBusy} onClick={onReconnect}>
            <RefreshCw size={14} />
            {t('etsyReconnect')}
          </button>
        )}
        <button
          type="button"
          className="btn-secondary"
          disabled={isBusy}
          onClick={() => onDisconnect(shop.shopId)}
        >
          {t('disconnectBtn')}
        </button>
      </div>
      {note && <p>{note}</p>}
    </section>
  );
}
