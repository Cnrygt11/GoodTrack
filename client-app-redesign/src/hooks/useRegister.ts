import { FormEvent, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ROUTES } from '../constants/routes';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import type { RegisterPayload } from '../types/api';
import {
  type FieldErrors,
  isStrongPassword,
  isValidEmail,
  isValidPhone,
  isValidUsername,
  joinPhoneNumber,
} from '../utils/validation';
import useRequest from './useRequest';

const REQUEST_KEY = 'register';

export interface RegisterValues {
  firstName: string;
  lastName: string;
  username: string;
  email: string;
  countryCode: string;
  phone: string;
  password: string;
  confirmation: string;
  role: RegisterPayload['role'];
}

const EMPTY: RegisterValues = {
  firstName: '',
  lastName: '',
  username: '',
  email: '',
  countryCode: '+90',
  phone: '',
  password: '',
  confirmation: '',
  role: 'seller',
};

const toPayload = (values: RegisterValues): RegisterPayload => ({
  firstname: values.firstName.trim(),
  lastname: values.lastName.trim(),
  username: values.username.trim(),
  email: values.email.trim(),
  phoneNumber: joinPhoneNumber(values.countryCode, values.phone),
  password: values.password,
  confirmPassword: values.confirmation,
  role: values.role,
});

function findErrors(values: RegisterValues): FieldErrors<RegisterValues> {
  const { username, email, phoneNumber } = toPayload(values);
  const errors: FieldErrors<RegisterValues> = {};
  if (!isValidUsername(username)) errors.username = 'usernameInvalid';
  if (!isValidEmail(email)) errors.email = 'emailInvalid';
  if (!isValidPhone(phoneNumber)) errors.phone = 'phoneInvalid';
  if (!isStrongPassword(values.password)) errors.password = 'passwordLengthError';
  if (values.password !== values.confirmation) errors.confirmation = 'passwordMismatch';
  for (const [field, value] of Object.entries(values)) {
    if (!value.trim()) errors[field as keyof RegisterValues] = 'fieldRequired';
  }
  return errors;
}

export default function useRegister() {
  const { t } = useSettings();
  const { showToast } = useToast();
  const { request, busyKeys } = useRequest();
  const navigate = useNavigate();
  const [values, setValues] = useState(EMPTY);
  const [errors, setErrors] = useState<FieldErrors<RegisterValues>>({});

  const change = (field: keyof RegisterValues, value: string) => {
    setValues((old) => ({ ...old, [field]: value }));
    setErrors((old) => ({ ...old, [field]: undefined }));
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    const found = findErrors(values);
    setErrors(found);
    if (Object.keys(found).length > 0) {
      showToast(t('fillFormCorrectly'), true);
      return;
    }
    const payload = toPayload(values);
    if (!(await request(REQUEST_KEY, () => api.register(payload)))) return;
    showToast(t('registerSuccess'));
    navigate(ROUTES.login, { state: { username: payload.username } });
  };

  return { values, errors, change, submit, isBusy: busyKeys.has(REQUEST_KEY) };
}
