import { MailCheck } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';

interface VerificationPendingProps {
  username: string;
  onClose: () => void;
}

/** E-postasını doğrulamamış kullanıcıya giriş yerine gösterilir. */
export default function VerificationPending({ username, onClose }: VerificationPendingProps) {
  const { t } = useSettings();

  return (
    <div className="auth-verification-pending">
      <div className="verification-pending-icon">
        <MailCheck size={26} />
      </div>
      <h3>{t('verificationEmailSent')}</h3>
      <p>{t('verificationEmailInstruction').replace('{username}', username)}</p>
      <button type="button" className="auth-submit seller" onClick={onClose}>
        {t('backToLogin')}
      </button>
    </div>
  );
}
