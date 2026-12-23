import { Lock } from 'lucide-react';
import { Link } from 'react-router-dom';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import useCredits from '../../hooks/useCredits';
import DataStatus from '../common/DataStatus';
import ManufacturerDirectory from './ManufacturerDirectory';

/** Üretici rehberi ücretli planlara açıktır; ücretsiz planda önizleme ve yükseltme bağlantısı görünür. */
export default function SearchMfrPage() {
  const { t } = useSettings();
  const { state, isPaidPlan } = useCredits();

  return (
    <DataStatus state={state}>
      {isPaidPlan ? (
        <ManufacturerDirectory />
      ) : (
        <div className="smfr-locked-container">
          <div className="smfr-locked-blur" inert>
            <ManufacturerDirectory />
          </div>
          <Link to={ROUTES.sellerCredits} className="smfr-lock-overlay">
            <span className="smfr-lock-card">
              <Lock size={48} className="smfr-lock-icon" />
              <strong className="smfr-lock-title">{t('findMfrUpgradeToUnlock')}</strong>
              <span className="btn-primary">{t('viewPlansBtn')}</span>
            </span>
          </Link>
        </div>
      )}
    </DataStatus>
  );
}
