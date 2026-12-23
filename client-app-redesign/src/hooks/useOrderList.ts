import { useMemo, useState } from 'react';
import type { Product } from '../types/api';
import { isInTab } from '../utils/orderStatus';
import { foldText } from '../utils/text';
import { useProductsQuery } from './useProductsData';

const createdAt = (order: Product) => (order.createdAt ? Date.parse(order.createdAt) : 0);

const searchText = (order: Product) =>
  foldText(
    [
      order.code,
      order.text,
      order.customerName,
      order.mfrName,
      order.sellerName,
      order.etsyReceiptId,
      ...Object.values(order.extras ?? {}).map((field) => field.value),
    ]
      .filter(Boolean)
      .join('\n'),
  );

/** Sipariş sayfalarının listesi: sekme, arama ve tarih sıralaması. */
export default function useOrderList(role: 'seller' | 'mfr', tab: string) {
  const { products, state } = useProductsQuery();
  const [sortOrder, setSortOrder] = useState<'desc' | 'asc'>('desc');
  const [search, setSearch] = useState('');

  const orders = useMemo(() => {
    const query = foldText(search.trim());
    const direction = sortOrder === 'desc' ? -1 : 1;
    return products
      .filter((p) => isInTab(p, tab, role) && (!query || searchText(p).includes(query)))
      .sort((a, b) => direction * (createdAt(a) - createdAt(b)));
  }, [products, tab, role, search, sortOrder]);

  return { products, orders, state, search, setSearch, sortOrder, setSortOrder };
}
