import { Link } from 'react-router-dom';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import styles from './FirstOrderSteps.module.css';

/** Hiç siparişi olmayan satıcıya uygulamanın sırasını anlatır. */
export default function FirstOrderSteps({ onCreateOrder }: { onCreateOrder: () => void }) {
  const { t } = useSettings();
  return (
    <>
      <ol className={styles.steps}>
        <li>{t('firstStepManufacturer')}</li>
        <li>{t('firstStepOrder')}</li>
        <li>{t('firstStepEtsy')}</li>
      </ol>
      <div className={styles.actions}>
        <Link to={ROUTES.sellerConnections} className="btn-secondary">
          {t('addNewManufacturer')}
        </Link>
        <button type="button" className="btn-primary" onClick={onCreateOrder}>
          {t('tabCreateOrder')}
        </button>
      </div>
    </>
  );
}
