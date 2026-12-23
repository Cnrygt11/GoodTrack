import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import './index.css';
import App from './App';
import { ErrorBoundary } from './components/common/ErrorBoundary';
import { ApiError } from './services/apiClient';

const FRESH_MS = 30_000;

/** Sunucunun reddettiği istek (4xx) yeniden denense de aynı yanıtı alır. */
const isRejected = (error: Error) =>
  error instanceof ApiError && error.status >= 400 && error.status < 500;

const queryClient = new QueryClient({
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

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ErrorBoundary>
      <QueryClientProvider client={queryClient}>
        <App />
      </QueryClientProvider>
    </ErrorBoundary>
  </StrictMode>,
);
