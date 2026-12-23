import { useState } from 'react';
import { useCreditPaymentHistory } from '../../hooks/useCreditHistory';
import { useSettings } from '../../context/SettingsContext';
import { CreditPayment } from '../../types/api';
import { formatOrderDate } from '../../utils/dateFormat';
import DataStatus from '../common/DataStatus';
import Pagination from '../ui/Pagination';
import styles from './CreditHistory.module.css';

export default function CreditPaymentTable() {
  const { t } = useSettings();
  const [page, setPage] = useState(1);
  const { data, state } = useCreditPaymentHistory(page);
  const locale = t('dateLocale');

  if (!data?.items.length) {
    return (
      <DataStatus state={state}>
        <p className={styles.empty}>{t('historyEmpty')}</p>
      </DataStatus>
    );
  }

  const title = (row: CreditPayment) => {
    if (!row.plan) return t('paymentPackage').replace('{count}', String(row.credits));
    return t(row.type === 'renewal' ? 'paymentPlanRenewal' : 'paymentPlan').replace(
      '{plan}',
      row.plan,
    );
  };

  return (
    <>
      {data.items.some((row) => row.isTestPayment) && (
        <p className={styles.note}>{t('paymentTestNote')}</p>
      )}
      <div className={styles['table-wrap']}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th scope="col">{t('paymentItem')}</th>
              <th scope="col" className={styles.number}>
                {t('paymentPrice')}
              </th>
              <th scope="col">{t('paymentStart')}</th>
              <th scope="col">{t('paymentEnd')}</th>
              <th scope="col">{t('paymentStatus')}</th>
            </tr>
          </thead>
          <tbody>
            {data.items.map((row) => (
              <tr key={row.id}>
                <td>
                  {title(row)}
                  {row.plan && (
                    <span className={styles.detail}>
                      {row.credits} {t('navCredits')}
                    </span>
                  )}
                </td>
                <td className={styles.number}>${row.price}</td>
                <td className={styles.date}>{formatOrderDate(row.periodStart, locale)}</td>
                <td className={styles.date}>
                  {row.periodEnd ? formatOrderDate(row.periodEnd, locale) : t('paymentNoEnd')}
                </td>
                <td>
                  <span className={styles.badge}>
                    {t(row.isTestPayment ? 'paymentStatusTest' : 'paymentStatusPaid')}
                  </span>
                </td>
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
