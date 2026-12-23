import { Check, ShieldCheck, Zap } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { TranslationKey } from '../../services/translations';
import type { SubscriptionPlanDetail } from '../../types/api';
import styles from './CreditsPage.module.css';

interface PlanCardProps {
  plan: SubscriptionPlanDetail;
  isCurrent: boolean;
  /** Alt plana düğmeyle geçilmez; bakiye ve özellik kaybı ancak plan iptaliyle, dönem sonunda olur. */
  isLower: boolean;
  isBusy: boolean;
  onUpgrade: () => void;
}

export default function PlanCard({ plan, isCurrent, isLower, isBusy, onUpgrade }: PlanCardProps) {
  const { t } = useSettings();
  const lockedText = isCurrent
    ? `${plan.plan} ${t('ownedPlanSuffix')}`
    : t(plan.price === 0 ? 'freePlanByCancelling' : 'lowerPlanLocked');

  return (
    <div
      className={`${styles['plan-card']} ${isCurrent ? styles['plan-card--active'] : ''} ${styles[`plan-card--${plan.plan.toLowerCase()}`] ?? ''}`}
    >
      {isCurrent && (
        <div className={styles['active-badge']}>
          <ShieldCheck size={14} className={styles['active-badge-icon']} />
          {t('currentPlanBadge')}
        </div>
      )}

      <div className={styles['plan-header']}>
        {/* Plan adı İngilizcedir; Türkçe büyük harf kuralı "ENTERPRİSE" yazdırmasın. */}
        <h4 lang="en" className={styles['plan-name']}>
          {plan.plan}
        </h4>
        <div className={styles['plan-price']}>
          <span className={styles['price-currency']}>$</span>
          <span className={styles['price-amount']}>{plan.price}</span>
          <span className={styles['price-period']}>{t('pricePerMonth')}</span>
        </div>
        <div className={styles['plan-credits-allocation']}>
          {plan.credits} {t('navCredits')}
        </div>
      </div>

      <div className={styles['plan-body']}>
        <div className={styles['features-label']}>{t('features')}</div>
        <ul className={styles['plan-features-list']}>
          {plan.features.map((feature) => (
            <li key={feature} className={styles['feature-item']}>
              <Check size={14} className={styles['feature-check-icon']} />
              <span>{t(feature as TranslationKey)}</span>
            </li>
          ))}
        </ul>
      </div>

      <div className={styles['plan-footer']}>
        {isCurrent || isLower ? (
          <button type="button" className={styles['btn-plan-active']} disabled>
            {lockedText}
          </button>
        ) : (
          <button
            type="button"
            className={styles['btn-plan-upgrade']}
            disabled={isBusy}
            onClick={onUpgrade}
          >
            <Zap size={14} className={styles['btn-upgrade-icon']} />
            {t('upgradeBtn')}
          </button>
        )}
      </div>
    </div>
  );
}
