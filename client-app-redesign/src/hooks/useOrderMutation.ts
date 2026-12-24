import { useCallback } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useToast } from '../context/ToastContext';
import type { Product } from '../types/api';
import { runOrderJob } from '../utils/orderRefresh';
import { patchOrder } from './useProductsData';
import useRequest from './useRequest';

interface OrderMutation {
  orderId: string;
  /** Yanıt beklenmeden karta uygulanan değişiklik; istek başarısız olursa geri alınır. */
  patch: Partial<Product>;
  request: () => Promise<unknown>;
  successMessage: string;
}

/**
 * Sipariş üzerindeki tek adımlık işlemler. Kilit sipariş başınadır: biri işlenirken diğer
 * siparişlerin düğmeleri çalışmaya devam eder.
 */
export default function useOrderMutation() {
  const queryClient = useQueryClient();
  const { showToast } = useToast();
  const { request, busyKeys } = useRequest();

  const run = useCallback(
    ({ orderId, patch, request: send, successMessage }: OrderMutation) =>
      request(orderId, async () => {
        const restore = patchOrder(queryClient, orderId, patch);
        try {
          await runOrderJob(queryClient, orderId, send);
        } catch (err: unknown) {
          restore();
          throw err;
        }
        showToast(successMessage);
      }),
    [queryClient, request, showToast],
  );

  return { run, busyIds: busyKeys };
}
