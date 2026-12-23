import type { QueryClient } from '@tanstack/react-query';
import { creditsKeys } from '../hooks/useCredits';
import { orderDetailKey } from '../hooks/useOrderDetail';
import { productKeys, removeProduct, upsertProduct } from '../hooks/useProductsData';
import { waitingOrdersKey } from '../hooks/useSellerAlert';
import { api, ApiError } from '../services/apiClient';

const FIRST_DELAY_MS = 300;
const MIN_INTERVAL_MS = 3000;
const MAX_SINGLE_READS = 3;

const pendingIds = new Set<string>();
let timer: number | undefined;
let lastRun = 0;
let activeJobs = 0;

/**
 * Değişen siparişi sunucudan yeniden okur. Art arda gelen değişiklikler (toplu Etsy aktarımı, hızlı
 * onaylar) birleştirilir; aksi halde her sipariş birkaç istek açar ve kullanıcı istek sınırına takılır.
 */
export function queueOrderRefresh(queryClient: QueryClient, orderId: string) {
  pendingIds.add(orderId);
  schedule(queryClient, Math.max(FIRST_DELAY_MS, lastRun + MIN_INTERVAL_MS - Date.now()));
}

/** Siparişi değiştiren isteği çalıştırır ve bitince siparişin son halini okutur. */
export async function runOrderJob<T>(
  queryClient: QueryClient,
  orderId: string,
  job: () => Promise<T>,
): Promise<T> {
  activeJobs += 1;
  try {
    return await job();
  } finally {
    activeJobs -= 1;
    queueOrderRefresh(queryClient, orderId);
  }
}

function schedule(queryClient: QueryClient, delay: number) {
  timer ??= window.setTimeout(() => {
    timer = undefined;
    // İşlem sürerken okunan liste, henüz işlenmemiş siparişi eski durumuyla geri getirirdi.
    if (activeJobs > 0) schedule(queryClient, FIRST_DELAY_MS);
    else refreshPending(queryClient);
  }, delay);
}

function refreshPending(queryClient: QueryClient) {
  const ids = [...pendingIds];
  pendingIds.clear();
  lastRun = Date.now();

  // Sipariş oluşması veya iptali bakiyeyi değiştirebilir (üretici onayı ve Etsy aktarımı dahil).
  void queryClient.invalidateQueries({ queryKey: creditsKeys.credits, exact: true });
  void queryClient.invalidateQueries({ queryKey: creditsKeys.history });
  void queryClient.invalidateQueries({ queryKey: waitingOrdersKey });

  ids.forEach((id) => void queryClient.invalidateQueries({ queryKey: orderDetailKey(id) }));
  if (ids.length > MAX_SINGLE_READS) {
    void queryClient.invalidateQueries({ queryKey: productKeys.products });
    return;
  }
  ids.forEach((id) => {
    api
      .getProductSummary(id)
      .then((order) => upsertProduct(queryClient, order))
      .catch((err: unknown) => {
        if (err instanceof ApiError && err.status === 404) removeProduct(queryClient, id);
        else void queryClient.invalidateQueries({ queryKey: productKeys.products });
      });
  });
}
