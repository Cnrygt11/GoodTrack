import { ChangeEvent } from 'react';
import { Link } from 'react-router-dom';
import { Loader2 } from 'lucide-react';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import useRegister, { type RegisterValues } from '../../hooks/useRegister';
import PasswordInput from '../common/PasswordInput';
import AuthField from './AuthField';

const COUNTRY_CODES = [
  { code: '+90', flag: '🇹🇷' },
  { code: '+1', flag: '🇺🇸' },
  { code: '+44', flag: '🇬🇧' },
  { code: '+49', flag: '🇩🇪' },
  { code: '+33', flag: '🇫🇷' },
  { code: '+39', flag: '🇮🇹' },
  { code: '+34', flag: '🇪🇸' },
  { code: '+994', flag: '🇦🇿' },
];

export default function RegisterForm() {
  const { t } = useSettings();
  const { values, errors, change, submit, isBusy } = useRegister();

  const field = (name: keyof RegisterValues) => ({
    value: values[name],
    onChange: (e: ChangeEvent<HTMLInputElement | HTMLSelectElement>) =>
      change(name, e.target.value),
    className: `auth-input-field${errors[name] ? ' has-error' : ''}`,
    'aria-invalid': Boolean(errors[name]),
  });
  const errorText = (name: keyof RegisterValues) => {
    const key = errors[name];
    return key && t(key);
  };

  return (
    <form onSubmit={submit} noValidate>
      <div className="auth-heading">
        <h1>{t('registerTitle')}</h1>
        <p>{t('registerSubtitle')}</p>
      </div>

      <div className="auth-grid-2">
        <AuthField id="reg-firstname" label={t('firstNameLabel')} error={errorText('firstName')}>
          <input
            {...field('firstName')}
            id="reg-firstname"
            type="text"
            autoComplete="given-name"
            placeholder={t('firstNamePlaceholder')}
          />
        </AuthField>
        <AuthField id="reg-lastname" label={t('lastNameLabel')} error={errorText('lastName')}>
          <input
            {...field('lastName')}
            id="reg-lastname"
            type="text"
            autoComplete="family-name"
            placeholder={t('lastNamePlaceholder')}
          />
        </AuthField>
      </div>

      <AuthField id="reg-username" label={t('username')} error={errorText('username')}>
        <input
          {...field('username')}
          id="reg-username"
          type="text"
          autoComplete="username"
          autoCapitalize="none"
          placeholder={t('username')}
          onChange={(e) => change('username', e.target.value.toLowerCase())}
        />
      </AuthField>

      <AuthField id="reg-email" label={t('emailAddressLabel')} error={errorText('email')}>
        <input
          {...field('email')}
          id="reg-email"
          type="email"
          autoComplete="email"
          placeholder={t('emailAddressPlaceholder')}
        />
      </AuthField>

      <AuthField id="reg-phone" label={t('phone')} error={errorText('phone')}>
        <div className="auth-phone-row">
          <select {...field('countryCode')} aria-label={t('countryCodeLabel')}>
            {COUNTRY_CODES.map(({ code, flag }) => (
              <option key={code} value={code}>
                {flag} {code}
              </option>
            ))}
          </select>
          <input
            {...field('phone')}
            id="reg-phone"
            type="tel"
            autoComplete="tel-national"
            placeholder="555 123 4567"
          />
        </div>
      </AuthField>

      <div className="auth-grid-2">
        <AuthField
          id="reg-password"
          label={t('password')}
          error={errorText('password')}
          hint={t('passwordHint')}
        >
          <PasswordInput
            {...field('password')}
            id="reg-password"
            autoComplete="new-password"
            placeholder={t('password')}
          />
        </AuthField>
        <AuthField id="reg-confirm" label={t('confirmPassword')} error={errorText('confirmation')}>
          <PasswordInput
            {...field('confirmation')}
            id="reg-confirm"
            autoComplete="new-password"
            placeholder={t('confirmPassword')}
          />
        </AuthField>
      </div>

      <AuthField id="reg-role" label={t('selectRole')}>
        <select {...field('role')} id="reg-role">
          <option value="seller">
            {t('seller')} {t('roleSellerInfo')}
          </option>
          <option value="mfr">
            {t('mfr')} {t('roleMfrInfo')}
          </option>
        </select>
      </AuthField>

      <button type="submit" className="auth-submit mfr" disabled={isBusy}>
        {isBusy ? <Loader2 className="animate-spin" size={18} /> : t('register')}
      </button>

      <p className="auth-alt-action">
        {t('alreadyHaveAccount')}{' '}
        <Link to={ROUTES.login} className="auth-alt-link">
          {t('login')}
        </Link>
      </p>
    </form>
  );
}
