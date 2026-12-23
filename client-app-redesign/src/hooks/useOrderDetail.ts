import { useQuery } from '@tanstack/react-query';
import { api } from '../services/apiClient';
import { toDataState } from '../utils/dataState';

/** Canlı sipariş bildirimleri de bu anahtarı tazeler. */
export const orderDetailKey = (id: string) => ['orderDetail', id] as const;

export default function useOrderDetail(id: string) {
  const query = useQuery({
    queryKey: orderDetailKey(id),
    queryFn: () => api.getProductById(id),
  });
  return { order: query.data, state: toDataState(query) };
}
