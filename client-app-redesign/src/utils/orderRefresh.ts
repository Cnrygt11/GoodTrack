import type { QueryClient } from '@tanstack/react-query';
import { creditsKeys } from '../hooks/useCredits';
import { orderDetailKey } from '../hooks/useOrderDetail';
import { productKeys, removeProduct, upsertProduct } from '../hooks/useProductsData';
import { waitingOrdersKey } from '../hooks/useSellerAlert';
import { api, ApiError } from '../services/apiClient';

const FIRST_DELAY_MS = 300;
const MIN_INTERVAL_MS = 3000;
const MAX_SINGLE_READS = 3;

interface RefreshQueue {
  pendingIds: Set<string>;
  timer: number | undefined;
  lastRun: number;
  activeJobs: number;
}

/** Her oturumun kuyruğu ayrıdır; önceki hesabın bekleyen siparişi yeni hesapta okunmaz. */
const queues = new WeakMap<QueryClient, RefreshQueue>();

function queueOf(queryClient: QueryClient): RefreshQueue {
  let queue = queues.get(queryClient);
  if (!queue) {
    queue = { pendingIds: new Set(), timer: undefined, lastRun: 0, activeJobs: 0 };
    queues.set(queryClient, queue);
  }
  return queue;
}

/**
 * Değişen siparişi sunucudan yeniden okur. Art arda gelen değişiklikler (toplu Etsy aktarımı, hızlı
 * onaylar) birleştirilir; aksi halde her sipariş birkaç istek açar ve kullanıcı istek sınırına takılır.
 */
export function queueOrderRefresh(queryClient: QueryClient, orderId: string) {
  const queue = queueOf(queryClient);
  queue.pendingIds.add(orderId);
  schedule(queryClient, Math.max(FIRST_DELAY_MS, queue.lastRun + MIN_INTERVAL_MS - Date.now()));
}

/** Oturum kapanınca bekleyen okumaları iptal eder. */
export function stopOrderRefresh(queryClient: QueryClient) {
  window.clearTimeout(queues.get(queryClient)?.timer);
  queues.delete(queryClient);
}

/** Siparişi değiştiren isteği çalıştırır ve bitince siparişin son halini okutur. */
export async function runOrderJob<T>(
  queryClient: QueryClient,
  orderId: string,
  job: () => Promise<T>,
): Promise<T> {
  const queue = queueOf(queryClient);
  queue.activeJobs += 1;
  try {
    return await job();
  } finally {
    queue.activeJobs -= 1;
    queueOrderRefresh(queryClient, orderId);
  }
}

function schedule(queryClient: QueryClient, delay: number) {
  const queue = queueOf(queryClient);
  queue.timer ??= window.setTimeout(() => {
    queue.timer = undefined;
    // İşlem sürerken okunan liste, henüz işlenmemiş siparişi eski durumuyla geri getirirdi.
    if (queue.activeJobs > 0) schedule(queryClient, FIRST_DELAY_MS);
    else refreshPending(queryClient, queue);
  }, delay);
}

function refreshPending(queryClient: QueryClient, queue: RefreshQueue) {
  const ids = [...queue.pendingIds];
  queue.pendingIds.clear();
  queue.lastRun = Date.now();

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
