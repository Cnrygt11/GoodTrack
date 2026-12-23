import { useCallback, useEffect, useMemo, useState } from 'react';
import type { Product } from '../types/api';
import { isInTab } from '../utils/orderStatus';
import { useMarkTabAsRead } from './useProductsData';

/**
 * Sekmelerdeki okunmamış sipariş sayıları ve kartlardaki "yeni" noktası. Sekme açılınca siparişler
 * okundu sayılır; hangilerinin yeni olduğu görülebilsin diye nokta sekmeden çıkana kadar kalır.
 */
export default function useUnseenOrders(
  products: Product[],
  role: 'seller' | 'mfr',
  tabs: readonly string[],
  /** Listesi ekranda olan sekme; liste görünmüyorsa null (görülmeyen sipariş okundu sayılmaz). */
  visibleTab: string | null,
) {
  const markTabAsRead = useMarkTabAsRead();
  const [fresh, setFresh] = useState<{ tab: string | null; ids: string[] }>({ tab: null, ids: [] });

  const unseen = useMemo(() => {
    const unread = products.filter((p) =>
      role === 'seller' ? p.isReadBySeller === false : p.isReadByMfr === false,
    );
    return Object.fromEntries(
      tabs.map((tab) => [tab, unread.filter((p) => isInTab(p, tab, role)).map((p) => p.id)]),
    );
  }, [products, role, tabs]);

  const visibleUnseen = visibleTab === null ? [] : unseen[visibleTab];
  const newIds = visibleUnseen.filter((id) => fresh.tab !== visibleTab || !fresh.ids.includes(id));
  if (fresh.tab !== visibleTab || newIds.length > 0) {
    setFresh({
      tab: visibleTab,
      ids: fresh.tab === visibleTab ? [...fresh.ids, ...newIds] : newIds,
    });
  }

  const hasVisibleUnseen = visibleUnseen.length > 0;
  useEffect(() => {
    if (visibleTab !== null && hasVisibleUnseen) markTabAsRead(visibleTab, role);
  }, [visibleTab, hasVisibleUnseen, role, markTabAsRead]);

  const dismiss = useCallback((orderId: string) => {
    setFresh((prev) => ({ ...prev, ids: prev.ids.filter((id) => id !== orderId) }));
  }, []);

  return {
    countOf: (tab: string) => (tab === visibleTab ? 0 : (unseen[tab]?.length ?? 0)),
    isFresh: (orderId: string) => fresh.ids.includes(orderId),
    dismiss,
  };
}
