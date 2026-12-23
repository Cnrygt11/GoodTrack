import { Link } from 'react-router-dom';
import { Coins } from 'lucide-react';
import useCredits from '../../hooks/useCredits';
import { useSettings } from '../../context/SettingsContext';
import { ROUTES } from '../../constants/routes';
import styles from './OrderCreditCost.module.css';

/** Sipariş formunda, göndermeden önce maliyeti ve kalan krediyi gösterir. */
export default function OrderCreditCost() {
  const { balance, isLoaded } = useCredits();
  const { t } = useSettings();

  if (!isLoaded) return null;

  const hasCredit = balance > 0;
  return (
    <p className={`${styles.cost} ${hasCredit ? '' : styles['cost--empty']}`}>
      <Coins size={16} aria-hidden="true" />
      <span>
        {hasCredit
          ? t('orderCostNote').replace('{count}', String(balance))
          : t('alertCreditsEmpty')}{' '}
        {!hasCredit && <Link to={ROUTES.sellerCredits}>{t('alertGetCredits')}</Link>}
      </span>
    </p>
  );
}
