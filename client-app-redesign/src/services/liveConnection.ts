import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { retryDelay } from '../utils/retryDelay';
import { getServerUrl, getValidToken } from './http';

/** Sunucunun değişiklik bildirimlerini gönderdiği bağlantı; başlatılması çağırana aittir. */
export function createLiveConnection() {
  return new HubConnectionBuilder()
    .withUrl(getServerUrl('/hubs/tracking'), {
      accessTokenFactory: async () => (await getValidToken()) ?? '',
    })
    .withAutomaticReconnect({
      nextRetryDelayInMilliseconds: ({ previousRetryCount }) => retryDelay(previousRetryCount),
    })
    .configureLogging(import.meta.env.DEV ? LogLevel.Warning : LogLevel.None)
    .build();
}
