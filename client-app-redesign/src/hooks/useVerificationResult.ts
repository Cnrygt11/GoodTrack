import { useEffect } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { extractErrorMessage, isServerMessage } from '../utils/errorUtils';

/** E-posta doğrulama bağlantısından dönen kullanıcıya sonucu bildirir ve adresi temizler. */
export default function useVerificationResult() {
  const { t } = useSettings();
  const { showToast } = useToast();
  const [searchParams, setSearchParams] = useSearchParams();
  const isVerified = searchParams.get('verified') === 'true';
  const error = searchParams.get('verificationError');

  useEffect(() => {
    if (isVerified) {
      showToast(t('verificationSuccess'));
    } else if (error) {
      // Adres çubuğundan gelen metin ancak sunucunun bilinen bir mesajıysa gösterilir.
      showToast(
        isServerMessage(error) ? extractErrorMessage(error) : t('verificationFailed'),
        true,
      );
    } else {
      return;
    }
    setSearchParams({}, { replace: true });
  }, [isVerified, error, showToast, t, setSearchParams]);
}
