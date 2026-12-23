import type { TranslationKey } from '../services/translations';

/** Formdaki alanların hataları; metin seçili dilde gösterilsin diye çeviri anahtarı tutulur. */
export type FieldErrors<T> = Partial<Record<keyof T, TranslationKey>>;

/** Sunucudaki ValidationPatterns ile aynı kurallar; biri değişirse öteki de değişmelidir. */
const USERNAME = /^[a-z0-9_]{3,15}$/;
const EMAIL =
  /^[a-zA-Z0-9]+(?:[._%+-][a-zA-Z0-9]+)*@[a-zA-Z0-9]+(?:[.-][a-zA-Z0-9]+)*\.[a-zA-Z]{2,}$/;
const PHONE = /^\+?[0-9\s\-()]{10,20}$/;
const PASSWORD = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&.#\-_])[A-Za-z\d@$!%*?&.#\-_]{8,20}$/;

export const isValidUsername = (value: string) => USERNAME.test(value);
export const isValidEmail = (value: string) => EMAIL.test(value);
export const isValidPhone = (value: string) => PHONE.test(value);
export const isStrongPassword = (value: string) => PASSWORD.test(value);

/** Baştaki 0'ın numaranın parçası olduğu tek ülke: İtalya. */
const KEEPS_LEADING_ZERO = '+39';

/** Ülke koduyla yazılan numarayı birleştirir: "+90" ve "0555 123 45 67" → "+905551234567". */
export function joinPhoneNumber(countryCode: string, typed: string): string {
  const digits = typed.replace(/\D/g, '');
  if (!digits) return '';
  // Numara ülke koduyla birlikte yapıştırılmış.
  if (typed.trim().startsWith('+')) return `+${digits}`;
  if (digits.startsWith('00')) return `+${digits.slice(2)}`;
  return countryCode + (countryCode === KEEPS_LEADING_ZERO ? digits : digits.replace(/^0/, ''));
}
