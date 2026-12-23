import { useLocation, useNavigate } from 'react-router-dom';
import { AlertTriangle, X } from 'lucide-react';
import useCreditAlert, { CreditAlert } from '../../hooks/useCreditAlert';
import { useSettings } from '../../context/SettingsContext';
import { ROUTES } from '../../constants/routes';
import { TranslationKey } from '../../services/translations';
import styles from './CreditAlertBanner.module.css';

const ETSY_SETTINGS = `${ROUTES.sellerProfile}?tab=integrations`;

function describe(alert: CreditAlert, t: (key: TranslationKey) => string) {
  if (alert.kind === 'waitingOrders') {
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
  const text =
    alert.kind === 'empty'
      ? t('alertCreditsEmpty')
      : t('alertCreditsLow').replace('{count}', String(alert.balance));
  return { text, action: t('alertGetCredits'), route: ROUTES.sellerCredits };
}

/** Satıcı sayfalarının üstünde kredi uyarısı. */
export default function CreditAlertBanner() {
  const { alert, dismiss } = useCreditAlert();
  const { t } = useSettings();
  const navigate = useNavigate();
  const { pathname } = useLocation();

  if (!alert) return null;

  const { text, action, route } = describe(alert, t);
  const alreadyThere = route.split('?')[0] === pathname;
  // Kredi sayfasında bakiye zaten görünür; orada yalnız bekleyen sipariş uyarısı anlamlıdır.
  if (alreadyThere && alert.kind !== 'waitingOrders') return null;

  return (
    <div
      className={`${styles.banner} ${alert.kind === 'low' ? '' : styles['banner--urgent']}`}
      role="status"
    >
      <AlertTriangle size={18} className={styles.icon} aria-hidden="true" />
      <p className={styles.text}>{text}</p>
      {!alreadyThere && (
        <button type="button" className={styles.action} onClick={() => navigate(route)}>
          {action}
        </button>
      )}
      {alert.kind === 'low' && (
        <button
          type="button"
          className={styles.dismiss}
          onClick={dismiss}
          aria-label={t('alertDismiss')}
        >
          <X size={16} />
        </button>
      )}
    </div>
  );
}
