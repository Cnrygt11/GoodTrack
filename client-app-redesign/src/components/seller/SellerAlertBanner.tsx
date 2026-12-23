import { AlertTriangle, X } from 'lucide-react';
import { Link, useLocation } from 'react-router-dom';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import useSellerAlert, { SellerAlert } from '../../hooks/useSellerAlert';
import type { TranslationKey } from '../../services/translations';
import styles from './SellerAlertBanner.module.css';

const ETSY_SETTINGS = `${ROUTES.sellerProfile}?tab=integrations`;
const CATALOG = `${ROUTES.sellerOrders}?tab=catalog`;

function describe(alert: SellerAlert, t: (key: TranslationKey) => string) {
  switch (alert.kind) {
    case 'etsyBroken':
      return {
        text: t('alertEtsyBroken').replace('{shop}', alert.shopName),
        action: t('etsyReconnect'),
        route: ETSY_SETTINGS,
      };
    case 'waitingOrders': {
      const text = t('alertWaitingOrders').replace('{count}', String(alert.count));
      return alert.canSync
        ? {
            text: `${text} ${t('alertWaitingSyncHint')}`,
            action: t('alertGoToSync'),
            route: ETSY_SETTINGS,
          }
        : {
            text: `${text} ${t('alertWaitingBuyHint')}`,
            action: t('alertGetCredits'),
            route: ROUTES.sellerCredits,
          };
    }
    case 'unassigned':
      return {
        text: t('alertUnassigned').replace('{count}', String(alert.count)),
        action: t('alertGoToCatalog'),
        route: CATALOG,
      };
    case 'empty':
      return {
        text: t('alertCreditsEmpty'),
        action: t('alertGetCredits'),
        route: ROUTES.sellerCredits,
      };
    case 'low':
      return {
        text: t('alertCreditsLow').replace('{count}', String(alert.balance)),
        action: t('alertGetCredits'),
        route: ROUTES.sellerCredits,
      };
  }
}

/** Satıcı sayfalarının üstünde, sipariş akışını etkileyen durumların uyarısı. */
export default function SellerAlertBanner() {
  const { alert, dismiss } = useSellerAlert();
  const { t } = useSettings();
  const { pathname, search } = useLocation();

  if (!alert) return null;

  const { text, action, route } = describe(alert, t);
  const isThere = pathname + search === route;
  // Kredi sayfasında bakiye zaten görünür.
  if (isThere && (alert.kind === 'empty' || alert.kind === 'low')) return null;

  const { kind } = alert;
  const isDismissible = kind === 'low' || kind === 'unassigned';

  return (
    <div
      className={`${styles.banner} ${isDismissible ? '' : styles['banner--urgent']}`}
      role="status"
    >
      <AlertTriangle size={18} className={styles.icon} aria-hidden="true" />
      <p className={styles.text}>{text}</p>
      {!isThere && (
        <Link to={route} className={styles.action}>
          {action}
        </Link>
      )}
      {isDismissible && (
        <button
          type="button"
          className={styles.dismiss}
          onClick={() => dismiss(kind)}
          aria-label={t('alertDismiss')}
        >
          <X size={16} />
        </button>
      )}
    </div>
  );
}
