import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../services/apiClient';
import { toDataState } from '../utils/dataState';
import { creditsKeys } from './useCredits';

/** Geçmişin bir sayfası. Başka cihazdaki işlemler de görünsün diye her açılışta tazelenir. */
function useHistoryPage<T>(kind: string, page: number, load: (page: number) => Promise<T>) {
  const query = useQuery({
    queryKey: [...creditsKeys.history, kind, page],
    queryFn: () => load(page),
    placeholderData: keepPreviousData,
    refetchOnMount: 'always',
  });
  return { data: query.data, state: toDataState(query) };
}

export const useCreditUsageHistory = (page: number) =>
  useHistoryPage('usage', page, api.getCreditUsageHistory);

export const useCreditPaymentHistory = (page: number) =>
  useHistoryPage('payments', page, api.getCreditPaymentHistory);
