import { useState } from 'react';
import { useCreditUsageHistory } from '../../hooks/useCreditHistory';
import { useSettings } from '../../context/SettingsContext';
import { TranslationKey } from '../../services/translations';
import { CreditTransactionType, CreditUsage } from '../../types/api';
import { formatOrderDate, formatOrderTime } from '../../utils/dateFormat';
import DataStatus from '../common/DataStatus';
import Pagination from '../ui/Pagination';
import styles from './CreditHistory.module.css';

const TYPE_LABELS: Record<CreditTransactionType, TranslationKey> = {
  welcome: 'usageWelcome',
  order: 'usageOrder',
  refund: 'usageRefund',
  refund_expired: 'usageRefundExpired',
  package: 'usagePackage',
  plan: 'usagePlan',
  plan_assigned: 'usagePlanAssigned',
  renewal: 'usageRenewal',
  grant: 'usageGrant',
};

function amountClass(amount: number) {
  if (amount > 0) return styles.positive;
  return amount < 0 ? styles.negative : '';
}

export default function CreditUsageTable() {
  const { t } = useSettings();
  const [page, setPage] = useState(1);
  const { data, state } = useCreditUsageHistory(page);
  const locale = t('dateLocale');

  if (!data?.items.length) {
    return (
      <DataStatus state={state}>
        <p className={styles.empty}>{t('historyEmpty')}</p>
      </DataStatus>
    );
  }

  const detail = (row: CreditUsage) => {
    if (!row.orderCode) return row.plan;
    return row.etsyReceiptId ? `${row.orderCode} · Etsy #${row.etsyReceiptId}` : row.orderCode;
  };

  return (
    <>
      <div className={styles['table-wrap']}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th scope="col">{t('historyDate')}</th>
              <th scope="col">{t('historyAction')}</th>
              <th scope="col" className={styles.number}>
                {t('historyCredits')}
              </th>
              <th scope="col" className={styles.number}>
                {t('historyBalance')}
              </th>
            </tr>
          </thead>
          <tbody>
            {data.items.map((row) => (
              <tr key={row.id}>
                <td className={styles.date}>
                  {formatOrderDate(row.createdAt, locale)}{' '}
                  <span className={styles.muted}>{formatOrderTime(row.createdAt, locale)}</span>
                </td>
                <td>
                  {t(TYPE_LABELS[row.type])}
                  {detail(row) && <span className={styles.detail}>{detail(row)}</span>}
                </td>
                <td className={`${styles.number} ${amountClass(row.amount)}`}>
                  {row.amount > 0 ? `+${row.amount}` : row.amount}
                </td>
                <td className={styles.number}>{row.balanceAfter}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <Pagination
        currentPage={page}
        totalPages={Math.ceil(data.totalCount / data.pageSize)}
        onPageChange={setPage}
      />
    </>
  );
}
