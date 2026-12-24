import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../services/apiClient';
import { toDataState } from '../utils/dataState';
import { orderKeys } from './useProductsData';

const PAGE_SIZE = 20;

/** Kargolanan ve iptal edilen siparişlerin istenen sayfası. */
export default function useArchivedOrders(page: number) {
  const query = useQuery({
    queryKey: orderKeys.archive(page),
    queryFn: () => api.getArchivedProducts(page, PAGE_SIZE),
    placeholderData: keepPreviousData, // Yeni sayfa gelene kadar eskisi durur.
    refetchOnMount: 'always', // Sipariş az önce kargolanmış olabilir.
  });
  const totalCount = query.data?.totalCount ?? query.data?.items.length ?? 0;

  return {
    orders: query.data?.items ?? [],
    totalCount,
    totalPages: Math.ceil(totalCount / PAGE_SIZE),
    state: toDataState(query),
  };
}
