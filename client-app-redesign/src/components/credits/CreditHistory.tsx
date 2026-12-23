import { useState } from 'react';
import { useSettings } from '../../context/SettingsContext';
import CreditPaymentTable from './CreditPaymentTable';
import CreditUsageTable from './CreditUsageTable';
import styles from './CreditHistory.module.css';

type HistoryTab = 'usage' | 'payments';

/** Kredi sayfasının geçmiş bölümü: kullanım ve ödeme ayrı sekmelerde. */
export default function CreditHistory() {
  const { t } = useSettings();
  const [tab, setTab] = useState<HistoryTab>('usage');

  return (
    <section className={styles.history} aria-label={t('historyTitle')}>
      <div className={styles.tabs}>
        <button type="button" aria-pressed={tab === 'usage'} onClick={() => setTab('usage')}>
          {t('usageHistoryTab')}
        </button>
        <button type="button" aria-pressed={tab === 'payments'} onClick={() => setTab('payments')}>
          {t('paymentHistoryTab')}
        </button>
      </div>
      {tab === 'usage' ? <CreditUsageTable /> : <CreditPaymentTable />}
    </section>
  );
}
