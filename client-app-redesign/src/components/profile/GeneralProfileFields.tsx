import { Mail, Phone } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { ProfileValues } from '../../hooks/useProfile';

interface GeneralProfileFieldsProps {
  username: string;
  values: ProfileValues;
  onChange: (patch: Partial<ProfileValues>) => void;
}

export default function GeneralProfileFields({
  username,
  values,
  onChange,
}: GeneralProfileFieldsProps) {
  const { t } = useSettings();

  return (
    <div className="profile-fields-stack">
      <div className="form-group">
        <label htmlFor="profile-username">{t('username')}</label>
        <input id="profile-username" type="text" value={`@${username}`} disabled />
      </div>

      <div className="form-row-responsive">
        <div className="form-group">
          <label htmlFor="profile-first-name">{t('firstName')}</label>
          <input
            id="profile-first-name"
            type="text"
            autoComplete="given-name"
            required
            value={values.firstName}
            onChange={(e) => onChange({ firstName: e.target.value })}
          />
        </div>
        <div className="form-group">
          <label htmlFor="profile-last-name">{t('lastName')}</label>
          <input
            id="profile-last-name"
            type="text"
            autoComplete="family-name"
            required
            value={values.lastName}
            onChange={(e) => onChange({ lastName: e.target.value })}
          />
        </div>
      </div>

      <div className="form-row-responsive">
        <div className="form-group">
          <label htmlFor="profile-email">{t('emailLabel')}</label>
          <div className="form-group-with-icon">
            <Mail size={14} />
            <input
              id="profile-email"
              type="email"
              autoComplete="email"
              required
              value={values.email}
              onChange={(e) => onChange({ email: e.target.value })}
            />
          </div>
        </div>
        <div className="form-group">
          <label htmlFor="profile-phone">{t('phone')}</label>
          <div className="form-group-with-icon">
            <Phone size={14} />
            <input
              id="profile-phone"
              type="tel"
              autoComplete="tel"
              required
              value={values.phoneNumber}
              onChange={(e) => onChange({ phoneNumber: e.target.value })}
              placeholder="+90 555 555 5555"
            />
          </div>
        </div>
      </div>
    </div>
  );
}
