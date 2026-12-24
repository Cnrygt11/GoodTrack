import { useEffect } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { useQueryClient, type QueryKey } from '@tanstack/react-query';
import { getServerUrl, getValidToken } from '../services/apiClient';
import { queueOrderRefresh, stopOrderRefresh } from '../utils/orderRefresh';
import { catalogKeys } from './useCatalogData';
import { connectionKeys } from './useConnectionsData';
import { waitingOrdersKey } from './useSellerAlert';

const MAX_RETRY_DELAY_MS = 30_000;
const retryDelay = (attempt: number) => Math.min(MAX_RETRY_DELAY_MS, 1000 * 2 ** attempt);

/** Sunucunun değişiklik bildirimlerini dinler. Sunucu uyur veya internet koparsa denemeyi bırakmaz. */
export default function useLiveUpdates(userId: string | undefined) {
  const queryClient = useQueryClient();

  useEffect(() => {
    if (!userId) return;
    let isStopped = false;
    let retryTimer: number | undefined;

    const refresh = (queryKey: QueryKey, exact = false) =>
      void queryClient.invalidateQueries({ queryKey, exact });
    // Bağlantı yokken kaçan bildirimlerin neyi değiştirdiği bilinemez.
    const refreshAll = () => void queryClient.invalidateQueries();

    const connection = new HubConnectionBuilder()
      .withUrl(getServerUrl('/hubs/tracking'), {
        accessTokenFactory: async () => (await getValidToken()) ?? '',
      })
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: ({ previousRetryCount }) => retryDelay(previousRetryCount),
      })
      .configureLogging(import.meta.env.DEV ? LogLevel.Warning : LogLevel.None)
      .build();

    connection.on('ReceiveOrderUpdate', (orderId: string) =>
      queueOrderRefresh(queryClient, orderId),
    );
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
    connection.onreconnected(refreshAll);

    const start = async (attempt: number) => {
      try {
        await connection.start();
        if (attempt > 0) refreshAll();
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
      void connection.stop();
    };
  }, [userId, queryClient]);
}
