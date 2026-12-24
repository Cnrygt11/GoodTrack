import { useCallback, useEffect, useState } from 'react';
import type { Product } from '../types/api';
import type { OrderRole } from '../utils/orderStatus';
import { useMarkTabAsRead, useOrderCounts } from './useProductsData';

interface FreshOrders {
  tab: string | null;
  ids: string[];
}

const withIds = (fresh: FreshOrders, ids: string[]): FreshOrders => ({
  ...fresh,
  ids: [...new Set([...fresh.ids, ...ids])],
});

/**
 * Sekmelerdeki okunmamış sipariş sayıları ve kartlardaki "yeni" noktası. Sekme açılınca siparişler
 * okundu sayılır; hangilerinin yeni olduğu görülebilsin diye nokta sekmeden çıkana kadar kalır.
 */
export default function useUnseenOrders(
  /** Görünen sekmenin ekrandaki sayfası. */
  orders: Product[],
  role: OrderRole,
  /** Listesi ekranda olan sekme; liste görünmüyorsa null (görülmeyen sipariş okundu sayılmaz). */
  visibleTab: string | null,
) {
  const markTabAsRead = useMarkTabAsRead();
  const unread = useOrderCounts()?.unread;
  const [fresh, setFresh] = useState<FreshOrders>({ tab: null, ids: [] });
  const [dismissedIds, setDismissedIds] = useState<string[]>([]);

  if (fresh.tab !== visibleTab) {
    setFresh({ tab: visibleTab, ids: [] });
    setDismissedIds([]);
  }

  const hasVisibleUnread = visibleTab !== null && (unread?.[visibleTab] ?? 0) > 0;
  useEffect(() => {
    if (visibleTab === null || !hasVisibleUnread) return;
    // Diğer sayfalardaki siparişler de okundu sayılır; noktaları o sayfa açılınca görünsün.
    void markTabAsRead(visibleTab, role).then((ids) => {
      setFresh((prev) => (prev.tab === visibleTab ? withIds(prev, ids) : prev));
      // Noktası kapatılmış sipariş yeniden değiştiyse yine yeni sayılır.
      setDismissedIds((prev) => prev.filter((id) => !ids.includes(id)));
    });
  }, [visibleTab, hasVisibleUnread, role, markTabAsRead]);

  const dismiss = useCallback(
    (orderId: string) => setDismissedIds((prev) => [...prev, orderId]),
    [],
  );

  const isUnread = (order: Product | undefined) =>
    (role === 'seller' ? order?.isReadBySeller : order?.isReadByMfr) === false;

  return {
    countOf: (tab: string) => (tab === visibleTab ? 0 : (unread?.[tab] ?? 0)),
    isFresh: (orderId: string) =>
      !dismissedIds.includes(orderId) &&
      (fresh.ids.includes(orderId) || isUnread(orders.find((order) => order.id === orderId))),
    dismiss,
  };
}
