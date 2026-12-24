import { useCallback } from 'react';
import { useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { api, type Product } from '../services/apiClient';
import type { OrderCounts, OrderPageRequest, PagedResult } from '../types/api';
import { isInTab, type OrderRole } from '../utils/orderStatus';

export interface OrderPageView extends OrderPageRequest {
  role: OrderRole;
}

/**
 * Sipariş sorgularının anahtarları. Hepsi `all` altındadır: bir sipariş değişince sekmeler, rozetler ve
 * arşiv birlikte yenilenir; biri eski kalırsa sipariş iki yerde birden veya hiçbir yerde görünmezdi.
 */
export const orderKeys = {
  all: ['orders'] as const,
  pages: ['orders', 'page'] as const,
  page: (view: OrderPageView) => ['orders', 'page', view] as const,
  counts: ['orders', 'counts'] as const,
  archive: (page: number) => ['orders', 'archive', page] as const,
};

type OrderPage = PagedResult<Product>;

/** Açık sipariş listelerini sunucudan yeniden okutur; kapalı olanlar açılınca okunur. */
export const refreshOrders = (queryClient: QueryClient) =>
  queryClient.invalidateQueries({ queryKey: orderKeys.all });

/** Sekme rozetlerindeki okunmamış sayıları ve etkin sipariş toplamı. */
export function useOrderCounts() {
  return useQuery({ queryKey: orderKeys.counts, queryFn: () => api.getOrderCounts() }).data;
}

const viewOf = (queryKey: readonly unknown[]) => queryKey[2] as OrderPageView;

function withOrderAt(page: OrderPage, order: Product, index: number): OrderPage {
  const others = page.items.filter((p) => p.id !== order.id);
  const wasRemoved = others.length === page.items.length;
  return {
    ...page,
    items: [...others.slice(0, index), order, ...others.slice(index)],
    totalCount: page.totalCount + (wasRemoved ? 1 : 0),
  };
}

function patchedPage(page: OrderPage, order: Product, view: OrderPageView): OrderPage {
  return isInTab(order, view.tab, view.role)
    ? { ...page, items: page.items.map((p) => (p.id === order.id ? order : p)) }
    : {
        ...page,
        items: page.items.filter((p) => p.id !== order.id),
        totalCount: page.totalCount - 1,
      };
}

/**
 * Yanıt beklenmeden siparişi ekranda değiştirir; yeni durumu sekmeye uymuyorsa sekmeden çıkarır.
 * Dönen işlev yalnız bu siparişi eski hâline getirir, aynı anda değişen diğerlerine dokunmaz.
 */
export function patchOrder(
  queryClient: QueryClient,
  orderId: string,
  patch: Partial<Product>,
): () => void {
  const undo = queryClient
    .getQueriesData<OrderPage>({ queryKey: orderKeys.pages })
    .flatMap(([queryKey, page]) => {
      const index = page?.items.findIndex((p) => p.id === orderId) ?? -1;
      if (!page || index < 0) return [];
      const before = page.items[index];
      // Yolda olan eski yanıt, değişikliği ekrandan geri almasın.
      void queryClient.cancelQueries({ queryKey, exact: true });
      queryClient.setQueryData<OrderPage>(
        queryKey,
        patchedPage(page, { ...before, ...patch }, viewOf(queryKey)),
      );
      return [
        () =>
          queryClient.setQueryData<OrderPage>(
            queryKey,
            (current) => current && withOrderAt(current, before, index),
          ),
      ];
    });
  return () => undo.forEach((restore) => restore());
}

/** Sekmenin rozetini hemen siler, siparişlerini okundu işaretler; yeni okunanların id'lerini döner. */
export function useMarkTabAsRead() {
  const queryClient = useQueryClient();
  return useCallback(
    async (tab: string, role: OrderRole): Promise<string[]> => {
      queryClient.setQueryData<OrderCounts>(
        orderKeys.counts,
        (counts) => counts && { ...counts, unread: { ...counts.unread, [tab]: 0 } },
      );
      try {
        const { orderIds } = await api.markStatusAsRead(tab);
        const readFlag = role === 'seller' ? { isReadBySeller: true } : { isReadByMfr: true };
        queryClient.setQueriesData<OrderPage>(
          { queryKey: orderKeys.pages },
          (page) =>
            page && {
              ...page,
              items: page.items.map((p) => (orderIds.includes(p.id) ? { ...p, ...readFlag } : p)),
            },
        );
        return orderIds;
      } catch (err: unknown) {
        // Okundu bilgisi işi etkilemez; sonraki açılışta yeniden denenir.
        console.error(`Failed to mark status ${tab} as read:`, err);
        return [];
      }
    },
    [queryClient],
  );
}
