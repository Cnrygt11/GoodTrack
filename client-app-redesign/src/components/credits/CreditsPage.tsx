import { useState } from 'react';
import { Zap } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useCreditPurchases from '../../hooks/useCreditPurchases';
import useCredits from '../../hooks/useCredits';
import { combineDataStates } from '../../utils/dataState';
import DataStatus from '../common/DataStatus';
import MockPaymentModal from '../ui/MockPaymentModal';
import CreditHistory from './CreditHistory';
import CreditSummary from './CreditSummary';
import PlanCard from './PlanCard';
import styles from './CreditsPage.module.css';

/** Ödeme penceresinde onaylanacak plan veya kredi paketi. */
interface Purchase {
  label: string;
  price: number;
  isSubscription: boolean;
  confirm: () => Promise<boolean>;
}

/** Bakiye, plan yükseltme ve iptali, tek seferlik kredi paketleri ve geçmiş. */
export default function CreditsPage() {
  const { t } = useSettings();
  const credits = useCredits();
  const purchases = useCreditPurchases();
  const [purchase, setPurchase] = useState<Purchase | null>(null);

  // Planlar sunucudan ucuzdan pahalıya gelir; dizideki sıra plan kademesidir.
  const currentRank = credits.plans.findIndex(
    (p) => p.plan.toLowerCase() === credits.plan.toLowerCase(),
  );

  return (
    <DataStatus state={combineDataStates(credits.state, purchases.state)}>
      <div className={styles['credits-container']}>
        <CreditSummary
          credits={credits}
          planPrice={credits.plans[currentRank]?.price}
          isBusy={purchases.isBusy}
          onCancelPlan={purchases.cancelPlan}
          onResumePlan={purchases.resumePlan}
        />

        <h3 className={styles['section-title-pricing']}>{t('subscriptionPlans')}</h3>
        <div className={styles['plans-grid']}>
          {credits.plans.map((plan, rank) => (
            <PlanCard
              key={plan.plan}
              plan={plan}
              isCurrent={rank === currentRank}
              isLower={rank < currentRank}
              isBusy={purchases.isBusy}
              onUpgrade={() =>
                setPurchase({
                  label: plan.plan,
                  price: plan.price,
                  isSubscription: true,
                  confirm: () => purchases.upgradePlan(plan.plan),
                })
              }
            />
          ))}
        </div>

        <h3 className={styles['section-title-pricing']}>{t('creditPackagesTitle')}</h3>
        <p className={styles['packages-subtitle']}>{t('creditPackagesSubtitle')}</p>
        <div className={styles['packages-grid']}>
          {purchases.packages.map((pack) => (
            <div
              key={pack.id}
              className={`${styles['package-card']} ${pack.popular ? styles['package-card--popular'] : ''}`}
            >
              {pack.popular && (
                <div className={styles['package-popular-badge']}>{t('popularBadge')}</div>
              )}
              <div className={styles['package-credits']}>
                {pack.credits} <span>{t('navCredits')}</span>
              </div>
              <div className={styles['package-price']}>
                <span className={styles['price-currency']}>$</span>
                <span className={styles['price-amount']}>{pack.price}</span>
              </div>
              <button
                type="button"
                className={styles['btn-plan-upgrade']}
                disabled={purchases.isBusy}
                onClick={() =>
                  setPurchase({
                    label: `${pack.credits} ${t('navCredits')}`,
                    price: pack.price,
                    isSubscription: false,
                    confirm: () => purchases.buyPackage(pack.id),
                  })
                }
              >
                <Zap size={14} className={styles['btn-upgrade-icon']} />
                {t('buyCreditsBtn')}
              </button>
            </div>
          ))}
        </div>

        <CreditHistory />

        {purchase && (
          <MockPaymentModal
            planName={purchase.label}
            planPrice={purchase.price}
            isSubscription={purchase.isSubscription}
            onConfirm={purchase.confirm}
            onClose={() => setPurchase(null)}
          />
        )}
      </div>
    </DataStatus>
  );
}
