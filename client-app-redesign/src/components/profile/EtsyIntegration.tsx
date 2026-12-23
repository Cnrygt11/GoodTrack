import { AlertCircle, CheckCircle2, Loader2, PlusCircle, Store } from 'lucide-react';
import { Link } from 'react-router-dom';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import useCredits from '../../hooks/useCredits';
import useEtsyIntegration from '../../hooks/useEtsyIntegration';
import { combineDataStates } from '../../utils/dataState';
import DataStatus from '../common/DataStatus';
import EtsyShopCard from './EtsyShopCard';
import EtsySyncActions from './EtsySyncActions';
import styles from './EtsyIntegration.module.css';

export default function EtsyIntegration() {
  const { t, language } = useSettings();
  const { isPaidPlan, state: creditsState } = useCredits();
  const etsy = useEtsyIntegration();
  const isBusy = etsy.busyTask !== null;

  return (
    <div className={styles.section}>
      <header className={styles.header}>
        <span className={styles.logo}>
          <Store size={24} aria-hidden="true" />
        </span>
        <div>
          <h3>{t('etsyTitle')}</h3>
          <p>{t('etsySubtitle')}</p>
        </div>
      </header>

      {etsy.outcome.problem && (
        <p className={`${styles.outcome} ${styles.problem}`} role="alert">
          <AlertCircle size={16} aria-hidden="true" />
          {etsy.outcome.problem}
        </p>
      )}
      {etsy.outcome.success && (
        <p className={`${styles.outcome} ${styles.success}`} role="status">
          <CheckCircle2 size={16} aria-hidden="true" />
          {etsy.outcome.success}
        </p>
      )}

      <DataStatus state={combineDataStates(creditsState, etsy.state)}>
        {isPaidPlan ? (
          <section className={styles.card}>
            <h4>
              <PlusCircle size={18} aria-hidden="true" />
              {t('etsyConnectTitle')}
            </h4>
            <p>{t('etsyConnectText')}</p>
            <button
              type="button"
              className={`btn-primary ${styles.action}`}
              disabled={isBusy}
              onClick={etsy.connect}
            >
              {etsy.busyTask === 'connect' ? (
                <Loader2 className="animate-spin" size={14} />
              ) : (
                <Store size={14} />
              )}
              {t('etsyConnectBtn')}
            </button>
          </section>
        ) : (
          <section className={styles.card}>
            <h4>{t('etsyPlanRequiredTitle')}</h4>
            <p>{t('etsyPlanRequiredText')}</p>
            <Link to={ROUTES.sellerCredits} className={`btn-primary ${styles.action}`}>
              {t('upgradeBtn')}
            </Link>
          </section>
        )}

        {etsy.shops.length === 0 ? (
          <p className={styles.empty}>{t('etsyNoShops')}</p>
        ) : (
          <>
            <h4 className={styles.listTitle}>
              {t('etsyConnectedShops').replace('{count}', String(etsy.shops.length))}
            </h4>
            {etsy.shops.map((shop) => (
              <EtsyShopCard
                key={shop.shopId}
                shop={shop}
                isBusy={isBusy}
                ordersArriveAutomatically={isPaidPlan && etsy.ordersArriveAutomatically}
                onReconnect={isPaidPlan ? etsy.connect : undefined}
                onDisconnect={etsy.disconnect}
              />
            ))}
            {isPaidPlan && etsy.shops.some((shop) => shop.isActive) && (
              <EtsySyncActions etsy={etsy} />
            )}
          </>
        )}
      </DataStatus>

      {/* Etsy, API kullanım koşullarında İngilizce atfın aynen gösterilmesini ister. */}
      <div className={styles.trademark}>
        {language === 'tr' && <p>{t('etsyTrademarkNote')}</p>}
        <p>{t('etsyOfficialAttribution')}</p>
      </div>
    </div>
  );
}
