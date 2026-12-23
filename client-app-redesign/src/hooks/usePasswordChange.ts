import { FormEvent, useState } from 'react';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import { storeSession } from '../services/session';
import { isStrongPassword } from '../utils/validation';
import useRequest from './useRequest';

const REQUEST_KEY = 'password';
const EMPTY = { current: '', next: '', confirmation: '' };

/** İki adımlı şifre değişikliği: önce mevcut şifre doğrulanır, sonra yenisi yazılır. */
export default function usePasswordChange() {
  const { showToast } = useToast();
  const { t } = useSettings();
  const { request, busyKeys } = useRequest();
  const [step, setStep] = useState<'verify' | 'renew' | null>(null);
  const [values, setValues] = useState(EMPTY);

  const close = () => {
    setStep(null);
    setValues(EMPTY);
  };

  const verify = async () => {
    if (await request(REQUEST_KEY, () => api.verifyPassword(values.current))) setStep('renew');
  };

  const renew = async () => {
    const { current, next, confirmation } = values;
    if (!isStrongPassword(next)) {
      showToast(t('passwordLengthError'), true);
      return;
    }
    if (next !== confirmation) {
      showToast(t('passwordMismatch'), true);
      return;
    }
    // Sunucu diğer oturumları kapatır ve bu cihaz için yeni token döner.
    const isChanged = await request(REQUEST_KEY, async () =>
      storeSession(await api.changePassword(current, next, confirmation)),
    );
    if (!isChanged) return;
    showToast(t('passwordChangeSuccess'));
    close();
  };

  return {
    step,
    values,
    change: (patch: Partial<typeof EMPTY>) => setValues((old) => ({ ...old, ...patch })),
    isBusy: busyKeys.has(REQUEST_KEY),
    start: () => setStep('verify'),
    cancel: close,
    submit: (e: FormEvent) => {
      e.preventDefault();
      void (step === 'verify' ? verify() : renew());
    },
  };
}

export type PasswordChangeState = ReturnType<typeof usePasswordChange>;
