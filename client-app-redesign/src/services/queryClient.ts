import { QueryClient } from '@tanstack/react-query';
import { ApiError } from './apiClient';

const FRESH_MS = 30_000;

/** Sunucunun reddettiği istek (4xx) yeniden denense de aynı yanıtı alır. */
const isRejected = (error: Error) =>
  error instanceof ApiError && error.status >= 400 && error.status < 500;

/** Önbellek oturuma özeldir; her oturum kendi istemcisini alır. */
export const createQueryClient = () =>
  new QueryClient({
    defaultOptions: {
      queries: {
        refetchOnWindowFocus: false,
        refetchOnReconnect: true,
        // Değişiklikleri canlı bağlantı bildirir; her sayfa geçişinde aynı veri yeniden istenmez.
        staleTime: FRESH_MS,
        // Çevrimdışıyken istek askıda kalmaz; sayfa hatayı ve "Yeniden Dene" düğmesini gösterir.
        networkMode: 'always',
        retry: (failureCount, error) => failureCount < 1 && !isRejected(error),
      },
      mutations: { networkMode: 'always' },
    },
  });
