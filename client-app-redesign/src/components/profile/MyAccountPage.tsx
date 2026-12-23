import { Store, User } from 'lucide-react';
import { useSearchParams } from 'react-router-dom';
import { useSettings } from '../../context/SettingsContext';
import usePasswordChange from '../../hooks/usePasswordChange';
import useProfile from '../../hooks/useProfile';
import DataStatus from '../common/DataStatus';
import DeactivateAccountSection from './DeactivateAccountSection';
import EtsyIntegration from './EtsyIntegration';
import PasswordChangeForm from './PasswordChangeForm';
import ProfileForm from './ProfileForm';

const ETSY_TAB = 'integrations';

/** Hesap bilgileri, şifre değişikliği ve satıcıda Etsy bağlantısı. */
export default function MyAccountPage() {
  const { t } = useSettings();
  const form = useProfile();
  const passwordChange = usePasswordChange();
  const [searchParams, setSearchParams] = useSearchParams();
  const isEtsyTab = !form.isMfr && searchParams.get('tab') === ETSY_TAB;

  if (passwordChange.step) {
    return (
      <div className="profile-page">
        <PasswordChangeForm form={passwordChange} />
      </div>
    );
  }

  return (
    <div className="profile-page">
      {!form.isMfr && (
        <div className="profile-tabs">
          <button
            type="button"
            className={`btn-tab${isEtsyTab ? '' : ' active'}`}
            onClick={() => setSearchParams({ tab: 'profile' })}
          >
            <User size={14} />
            {t('profileInfoTab')}
          </button>
          <button
            type="button"
            className={`btn-tab${isEtsyTab ? ' active' : ''}`}
            onClick={() => setSearchParams({ tab: ETSY_TAB })}
          >
            <Store size={14} />
            {t('etsyTitle')}
          </button>
        </div>
      )}

      {isEtsyTab ? (
        <div className="card profile-integrations-card">
          <EtsyIntegration />
        </div>
      ) : (
        <DataStatus state={form.state}>
          <ProfileForm form={form} onChangePassword={passwordChange.start} />
          <DeactivateAccountSection />
        </DataStatus>
      )}
    </div>
  );
}
