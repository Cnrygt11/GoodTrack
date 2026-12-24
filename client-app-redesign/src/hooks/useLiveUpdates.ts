import { useEffect } from 'react';
import type { HubConnection } from '@microsoft/signalr';
import { useQueryClient, type QueryClient, type QueryKey } from '@tanstack/react-query';
import { queueOrderRefresh, stopOrderRefresh } from '../utils/orderRefresh';
import { retryDelay } from '../utils/retryDelay';
import { catalogKeys } from './useCatalogData';
import { connectionKeys } from './useConnectionsData';
import { waitingOrdersKey } from './useSellerAlert';

/** Hangi bildirimin hangi verileri yenileyeceği. */
function listen(connection: HubConnection, queryClient: QueryClient) {
  const refresh = (queryKey: QueryKey, exact = false) =>
    void queryClient.invalidateQueries({ queryKey, exact });

  connection.on('ReceiveOrderUpdate', (orderId: string) => queueOrderRefresh(queryClient, orderId));
  connection.on('ReceiveSkippedEtsyOrder', () => refresh(waitingOrdersKey));
  connection.on('ReceiveCatalogUpdate', () => refresh(catalogKeys.catalog));
  connection.on('ReceiveConnectionRequest', () => {
    refresh(connectionKeys.incoming);
    refresh(connectionKeys.sent);
  });
  connection.on('ReceiveConnectionUpdate', () => {
    refresh(connectionKeys.connections, true);
    refresh(catalogKeys.catalog); // Ayrılan üreticinin katalog atamaları da kalkar.
  });
  // Bağlantı yokken kaçan bildirimlerin neyi değiştirdiği bilinemez.
  connection.onreconnected(() => void queryClient.invalidateQueries());
}

/** Sunucunun değişiklik bildirimlerini dinler. Sunucu uyur veya internet koparsa denemeyi bırakmaz. */
export default function useLiveUpdates(userId: string | undefined) {
  const queryClient = useQueryClient();

  useEffect(() => {
    if (!userId) return;
    let isStopped = false;
    let retryTimer: number | undefined;
    let connection: HubConnection | undefined;

    const start = async (attempt: number) => {
      try {
        // Bağlantı kodu yalnız giriş yapmış kullanıcıya gerekir; açılışta indirilmez.
        const { createLiveConnection } = await import('../services/liveConnection');
        if (isStopped) return;
        if (!connection) {
          connection = createLiveConnection();
          listen(connection, queryClient);
        }
        await connection.start();
        if (attempt > 0) void queryClient.invalidateQueries();
      } catch {
        if (isStopped) return;
        retryTimer = window.setTimeout(() => void start(attempt + 1), retryDelay(attempt));
      }
    };
    void start(0);

    return () => {
      isStopped = true;
      window.clearTimeout(retryTimer);
      stopOrderRefresh(queryClient);
      void connection?.stop();
    };
  }, [userId, queryClient]);
}
