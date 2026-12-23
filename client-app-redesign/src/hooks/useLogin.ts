import { FormEvent, useState } from 'react';
import { useLocation } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import { EMAIL_UNVERIFIED } from '../utils/errorUtils';
import type { FieldErrors } from '../utils/validation';
import useRequest from './useRequest';

const REQUEST_KEY = 'login';

interface LoginValues {
  username: string;
  password: string;
}

export default function useLogin() {
  const { login } = useAuth();
  const { t } = useSettings();
  const { showToast } = useToast();
  const { request, busyKeys } = useRequest();
  const { state } = useLocation(); // Kayıttan gelen kullanıcının adı hazır yazılır.
  const [values, setValues] = useState<LoginValues>({
    username: state?.username ?? '',
    password: '',
  });
  const [errors, setErrors] = useState<FieldErrors<LoginValues>>({});
  const [isUnverified, setIsUnverified] = useState(false);

  const change = (field: keyof LoginValues, value: string) => {
    setValues((old) => ({ ...old, [field]: value }));
    setErrors((old) => ({ ...old, [field]: undefined }));
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    const username = values.username.trim();
    if (!username || !values.password) {
      setErrors({
        username: username ? undefined : 'fieldRequired',
        password: values.password ? undefined : 'fieldRequired',
      });
      showToast(t('fillAllFields'), true);
      return;
    }
    await request(REQUEST_KEY, async () => {
      try {
        const session = await api.login(username, values.password);
        showToast(t('loginSuccess'));
        login(session);
      } catch (err: unknown) {
        if (err instanceof Error && err.message === EMAIL_UNVERIFIED) setIsUnverified(true);
        throw err;
      }
    });
  };

  return {
    values,
    errors,
    change,
    submit,
    isBusy: busyKeys.has(REQUEST_KEY),
    isUnverified,
    closeVerification: () => setIsUnverified(false),
  };
}
