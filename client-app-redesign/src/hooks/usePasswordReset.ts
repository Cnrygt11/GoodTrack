import { useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import { api } from '../services/apiClient';
import { useSettings } from '../context/SettingsContext';
import { extractErrorMessage } from '../utils/errorUtils';

export function useForgotPassword() {
  const { language } = useSettings();
  const request = useMutation({ mutationFn: api.forgotPassword });
  return {
    submit: (email: string) => request.mutate(email.trim()),
    submitting: request.isPending,
    message: request.data ? extractErrorMessage(request.data.message, language) : null,
    error: request.error ? extractErrorMessage(request.error, language) : null,
  };
}

/** Token adresin '#' bölümündedir; şifre değişince adresten silinir. */
function takeTokenFromUrl(): string {
  return new URLSearchParams(window.location.hash.slice(1)).get('token') ?? '';
}

export function useResetPassword(onSuccess: (message: string) => void) {
  const { t, language } = useSettings();
  const [token] = useState(takeTokenFromUrl);
  const [mismatch, setMismatch] = useState(false);
  const request = useMutation({
    mutationFn: ({ password, confirm }: { password: string; confirm: string }) =>
      api.resetPassword(token, password, confirm),
    onSuccess: (data) => {
      window.history.replaceState({}, document.title, window.location.pathname);
      onSuccess(extractErrorMessage(data.message, language));
    },
  });

  let error: string | null = null;
  if (!token) error = t('resetPasswordMissingToken');
  else if (mismatch) error = t('passwordMismatch');
  else if (request.error) error = extractErrorMessage(request.error, language);

  return {
    hasToken: token !== '',
    submitting: request.isPending,
    error,
    submit: (password: string, confirm: string) => {
      setMismatch(password !== confirm);
      if (password === confirm) request.mutate({ password, confirm });
    },
  };
}
