import { useMutation } from '@tanstack/react-query';
import { ROUTES } from '../constants/routes';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import { extractErrorMessage } from '../utils/errorUtils';

export function useAdminPasswordReset() {
  const { t, language } = useSettings();
  const { showToast } = useToast();
  // Token yalnız bu ekranda tutulur; sayfadan çıkınca bellekten de silinir.
  const request = useMutation({ mutationFn: api.createPasswordResetLink, gcTime: 0, retry: false });

  const link = request.data
    ? {
        username: request.data.username,
        url: `${window.location.origin}${ROUTES.resetPassword}#token=${request.data.token}`,
        validUntil: new Date(request.data.expiresAt).toLocaleTimeString(language, {
          hour: '2-digit',
          minute: '2-digit',
        }),
      }
    : null;

  return {
    link,
    creating: request.isPending,
    error: request.error ? extractErrorMessage(request.error, language) : null,
    create: (username: string) => request.mutate(username.trim()),
    copy: async (url: string) => {
      try {
        await navigator.clipboard.writeText(url);
        showToast(t('adminResetCopied'));
      } catch {
        showToast(t('adminResetCopyFailed'), true);
      }
    },
  };
}
