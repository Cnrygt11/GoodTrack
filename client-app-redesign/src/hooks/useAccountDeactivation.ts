import { FormEvent, useState } from 'react';
import { useAuth } from '../context/AuthContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import useRequest from './useRequest';

const REQUEST_KEY = 'deactivate';

/** Hesabı pasifleştirme penceresi; şifre doğruysa hesabı kapatır ve oturumdan çıkar. */
export default function useAccountDeactivation() {
  const { t } = useSettings();
  const { logout } = useAuth();
  const { showToast } = useToast();
  const { request, busyKeys } = useRequest();
  const isBusy = busyKeys.has(REQUEST_KEY);

  const [isOpen, setIsOpen] = useState(false);
  const [password, setPassword] = useState('');

  const close = () => {
    if (isBusy) return;
    setIsOpen(false);
    setPassword('');
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!(await request(REQUEST_KEY, () => api.deactivateAccount(password)))) return;
    showToast(t('deactivateSuccess'));
    logout();
  };

  return { isOpen, open: () => setIsOpen(true), close, password, setPassword, isBusy, submit };
}
