import { useConfirm } from '../../context/ConfirmContext';
import { useSettings } from '../../context/SettingsContext';
import type useCredits from '../../hooks/useCredits';
import { formatLongDate } from '../../utils/dateFormat';
import styles from './CreditsPage.module.css';

interface CreditSummaryProps {
  credits: ReturnType<typeof useCredits>;
  planPrice: number | undefined;
  isBusy: boolean;
  onCancelPlan: () => Promise<boolean>;
  onResumePlan: () => Promise<boolean>;
}

/** Kalan kredi, plan ve planın iptali veya sürdürülmesi. */
export default function CreditSummary({
  credits,
  planPrice,
  isBusy,
  onCancelPlan,
  onResumePlan,
}: CreditSummaryProps) {
  const { t } = useSettings();
  const confirm = useConfirm();
  const { balance, purchasedCredits, plan, isPaidPlan, renewsAt, cancelAtPeriodEnd } = credits;
  const renewalDate = formatLongDate(renewsAt, t('dateLocale'));

  const cancelPlan = async () => {
    const accepted = await confirm({
      title: t('planCancelTitle'),
      message: t('planCancelConfirm').replace('{date}', renewalDate),
      confirmText: t('planCancelBtn'),
      cancelText: t('planKeepBtn'),
      isDestructive: true,
    });
    if (accepted) await onCancelPlan();
  };

  return (
    <section className={styles['current-credits-panel']}>
      <div className={styles['credits-info-box']}>
        <h2 className={styles['credits-panel-title']}>{t('creditsTitle')}</h2>
        <p className={styles['credits-panel-subtitle']}>
          {t('currentPlan')}:{' '}
          <strong lang="en" className={styles['highlight-plan-name']}>
            {plan}
          </strong>
        </p>
        {renewalDate && (
          <p className={styles['credits-panel-date']}>
            {t(cancelAtPeriodEnd ? 'planEndDate' : 'renewDate')}: <span>{renewalDate}</span>
          </p>
        )}
        {isPaidPlan && (
          <div className={styles['renewal']}>
            <p>
              {cancelAtPeriodEnd
                ? t('planCancelledDesc').replace('{date}', renewalDate)
                : t('planAutoRenews').replace('{price}', `$${planPrice ?? ''}`)}
            </p>
            <button
              type="button"
              className={`${styles['renewal-btn']} ${cancelAtPeriodEnd ? '' : styles['renewal-btn--cancel']}`}
              disabled={isBusy}
              onClick={cancelAtPeriodEnd ? onResumePlan : cancelPlan}
            >
              {t(cancelAtPeriodEnd ? 'planResumeBtn' : 'planCancelBtn')}
            </button>
          </div>
        )}
      </div>

      <div className={styles['credits-value-box']}>
        <div className={styles['credits-large-number']}>{balance}</div>
        <div className={styles['credits-large-label']}>{t('remainingCredits')}</div>
        <dl className={styles['credits-breakdown']}>
          <div>
            <dt>{t('planCreditsLabel')}</dt>
            <dd>{balance - purchasedCredits}</dd>
            <dd>{t('planCreditsHint').replace('{date}', renewalDate)}</dd>
          </div>
          <div>
            <dt>{t('permanentCreditsLabel')}</dt>
            <dd>{purchasedCredits}</dd>
            <dd>{t('permanentCreditsHint')}</dd>
          </div>
        </dl>
      </div>
    </section>
  );
}
