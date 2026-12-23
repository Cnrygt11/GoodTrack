import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../services/apiClient';
import { creditsKeys } from './useCredits';

/** Kullanım geçmişinin bir sayfası. Başka cihazdaki işlemler de görünsün diye her açılışta tazelenir. */
export function useCreditUsageHistory(page: number) {
  return useQuery({
    queryKey: [...creditsKeys.history, 'usage', page],
    queryFn: () => api.getCreditUsageHistory(page),
    placeholderData: keepPreviousData,
    refetchOnMount: 'always',
  });
}

/** Ödeme geçmişinin bir sayfası. */
export function useCreditPaymentHistory(page: number) {
  return useQuery({
    queryKey: [...creditsKeys.history, 'payments', page],
    queryFn: () => api.getCreditPaymentHistory(page),
    placeholderData: keepPreviousData,
    refetchOnMount: 'always',
  });
}
