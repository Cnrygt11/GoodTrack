import { ChangeEvent } from 'react';
import { Link } from 'react-router-dom';
import { Loader2 } from 'lucide-react';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import useLogin from '../../hooks/useLogin';
import PasswordInput from '../common/PasswordInput';
import AuthField from './AuthField';
import VerificationPending from './VerificationPending';

export default function LoginForm() {
  const { t } = useSettings();
  const { values, errors, change, submit, isBusy, isUnverified, closeVerification } = useLogin();

  if (isUnverified) {
    return <VerificationPending username={values.username.trim()} onClose={closeVerification} />;
  }

  const field = (name: keyof typeof values) => ({
    id: `login-${name}`,
    value: values[name],
    onChange: (e: ChangeEvent<HTMLInputElement>) => change(name, e.target.value),
    className: `auth-input-field${errors[name] ? ' has-error' : ''}`,
    'aria-invalid': Boolean(errors[name]),
  });
  const errorText = (name: keyof typeof values) => {
    const key = errors[name];
    return key && t(key);
  };

  return (
    <form onSubmit={submit} noValidate>
      <div className="auth-heading">
        <h1>{t('loginTitle')}</h1>
        <p>{t('loginSubtitle')}</p>
      </div>

      <AuthField id="login-username" label={t('username')} error={errorText('username')}>
        <input
          {...field('username')}
          type="text"
          autoComplete="username"
          autoCapitalize="none"
          placeholder={t('username')}
        />
      </AuthField>
      <AuthField id="login-password" label={t('password')} error={errorText('password')}>
        <PasswordInput
          {...field('password')}
          autoComplete="current-password"
          placeholder={t('password')}
        />
      </AuthField>

      <Link to={ROUTES.forgotPassword} className="auth-forgot-link">
        {t('forgotPasswordLink')}
      </Link>

      <button type="submit" className="auth-submit seller" disabled={isBusy}>
        {isBusy ? <Loader2 className="animate-spin" size={18} /> : t('login')}
      </button>

      <p className="auth-alt-action">
        {t('dontHaveAccount')}{' '}
        <Link to={ROUTES.register} className="auth-alt-link">
          {t('register')}
        </Link>
      </p>
    </form>
  );
}
