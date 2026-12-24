import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../services/apiClient';
import { toDataState } from '../utils/dataState';
import type { OrderRole } from '../utils/orderStatus';
import useDebouncedValue from './useDebouncedValue';
import { orderKeys, useOrderCounts, type OrderPageView } from './useProductsData';
import useServerPage, { pageCount } from './useServerPage';

const PAGE_SIZE = 20;

/** Sipariş sayfalarının listesi: sekme, arama, tarih sıralaması ve sayfalama sunucuda yapılır. */
export default function useOrderList(role: OrderRole, tab: string) {
  const [sortOrder, setSortOrder] = useState<'desc' | 'asc'>('desc');
  const [search, setSearch] = useState('');
  const searched = useDebouncedValue(search.trim());
  const { page, setPage } = useServerPage(`${tab}|${sortOrder}|${searched}`);
  const counts = useOrderCounts();

  const view: OrderPageView = {
    role,
    tab,
    sort: sortOrder,
    search: searched,
    page,
    pageSize: PAGE_SIZE,
  };
  const query = useQuery({
    queryKey: orderKeys.page(view),
    queryFn: () => api.getActiveOrders(view),
    // Yeni sayfa gelene kadar eskisi durur; başka sekmenin siparişleri ise gösterilmez.
    placeholderData: (previous, previousQuery) =>
      (previousQuery?.queryKey[2] as OrderPageView | undefined)?.tab === tab ? previous : undefined,
  });

  const totalPages = pageCount(query.data?.totalCount ?? 0, PAGE_SIZE);
  // Son sayfadaki son sipariş başka sekmeye geçince boş sayfada kalınmaz.
  if (query.data && !query.isPlaceholderData && page > totalPages) setPage(totalPages);

  return {
    orders: query.data?.items ?? [],
    /** Hiçbir sekmede sipariş yok; sayı bilinmiyorsa false. */
    isFirstUse: counts?.total === 0,
    state: toDataState(query),
    page,
    totalPages,
    setPage,
    search,
    setSearch,
    sortOrder,
    setSortOrder,
  };
}
