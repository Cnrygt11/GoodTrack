import { useState, useEffect, useCallback } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, BASE_URL } from '../services/apiClient';
import { EtsyConnectionInfo, EtsyOrderSyncResult } from '../types/api';
import { extractErrorMessage } from '../utils/errorUtils';
import { summarizeOrderSync } from '../utils/etsySyncSummary';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { creditsKeys } from './useCredits';
import { waitingOrdersKey } from './useCreditAlert';

export type { EtsyConnectionInfo };

/** React Query anahtarı — Etsy bağlantıları + platform webhook yapılandırması. */
export const etsyKeys = {
  integration: ['etsyIntegration'] as const,
};

/**
 * Etsy entegrasyon durumunu yöneten hook. Sipariş aktarımı Etsy Open API üzerinden
 * PERİYODİK EŞİTLEME (polling) ile yapılır; Etsy'nin genel kullanıma açık webhook'u
 * bulunmadığından arayüzde webhook/imza-anahtarı yapılandırması sunulmaz.
 */
export function useEtsyIntegration() {
  const { t, language } = useSettings();
  const confirm = useConfirm();
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);

  const [connectLoading, setConnectLoading] = useState(false);
  const [syncListingsLoading, setSyncListingsLoading] = useState(false);
  const [syncOrdersLoading, setSyncOrdersLoading] = useState(false);
  const [actionSuccessMessage, setActionSuccessMessage] = useState<string | null>(null);

  const integrationQuery = useQuery({
    queryKey: etsyKeys.integration,
    queryFn: async () => {
      const [connections, config] = await Promise.all([
        api.getEtsyConnections(),
        api.getEtsyWebhookConfig(),
      ]);
      return { connections: connections ?? [], platformConfigured: config?.platformConfigured ?? false };
    },
  });

  const connections = integrationQuery.data?.connections ?? [];
  const platformWebhookConfigured = integrationQuery.data?.platformConfigured ?? false;
  const loading = integrationQuery.isPending;

  // Sorgu hatası, aksiyon hatalarıyla aynı banner'da gösterilir.
  const displayError = error
    ?? (integrationQuery.isError
      ? extractErrorMessage(integrationQuery.error, language)
      : null);

  const fetchConnectionInfo = useCallback(
    () => queryClient.invalidateQueries({ queryKey: etsyKeys.integration }).then(() => {}),
    [queryClient],
  );

  useEffect(() => {
    // Check URL parameters for OAuth result
    const params = new URLSearchParams(window.location.search);
    const hasError = params.get('etsy_connected') === 'false';
    const errorMsg = params.get('error');
    if (hasError && errorMsg) {
      setError(extractErrorMessage(errorMsg));
      window.history.replaceState(
        {},
        document.title,
        window.location.pathname + '?tab=integrations',
      );
    } else if (params.get('etsy_connected') === 'true') {
      const shopName = params.get('shop_name');
      setActionSuccessMessage(
        shopName
          ? t('etsyShopLinked').replace('{shop}', decodeURIComponent(shopName))
          : t('etsyShopLinkedDefault'),
      );
      window.history.replaceState(
        {},
        document.title,
        window.location.pathname + '?tab=integrations',
      );
    }
  }, [t]);

  const connectEtsy = useCallback(async () => {
    setConnectLoading(true);
    setError(null);
    try {
      const callbackUrl = `${BASE_URL}/etsyauth/callback`; // must match Etsy developer dashboard's registered redirect_uri
      const frontendUrl = `${window.location.origin}/seller/profile?tab=integrations`;

      const result = await api.connectEtsy({ callbackUrl, frontendUrl });

      if (result && result.oauthUrl) {
        window.location.href = result.oauthUrl;
      } else {
        throw new Error('OAuth URL alınamadı.');
      }
    } catch (err: unknown) {
      setError(extractErrorMessage(err));
      setConnectLoading(false);
    }
  }, []);

  const disconnectShop = useCallback(async (shopId: string) => {
    const accepted = await confirm({
      title: t('removeConnectionTitle'),
      message: t('etsyDisconnectConfirm'),
      confirmText: t('disconnectConfirmBtn'),
      isDestructive: true,
    });
    if (!accepted) return;
    try {
      await api.disconnectEtsyShop(shopId);
      await fetchConnectionInfo();
      queryClient.invalidateQueries({ queryKey: waitingOrdersKey });
      setActionSuccessMessage(t('etsyDisconnected'));
      setTimeout(() => setActionSuccessMessage(null), 3000);
    } catch (err: unknown) {
      setError(extractErrorMessage(err));
    }
  }, [confirm, fetchConnectionInfo, queryClient, t]);

  const syncListings = useCallback(async () => {
    setSyncListingsLoading(true);
    setActionSuccessMessage(null);
    setError(null);

    try {
      await api.syncEtsyListings();
      setActionSuccessMessage(t('etsyListingsImported'));
      await fetchConnectionInfo();
    } catch (err: unknown) {
      setError(extractErrorMessage(err));
    } finally {
      setSyncListingsLoading(false);
    }
  }, [fetchConnectionInfo, t]);

  const runOrderSync = useCallback(async (run: () => Promise<EtsyOrderSyncResult | null>) => {
    setSyncOrdersLoading(true);
    setActionSuccessMessage(null);
    setError(null);

    try {
      const res = await run();
      if (!res) return;
      const summary = summarizeOrderSync(res, t);
      setActionSuccessMessage(summary.success);
      setError(summary.warning);
      // Aktarılan her sipariş bir kredi düşürür.
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: creditsKeys.credits, exact: true }),
        queryClient.invalidateQueries({ queryKey: waitingOrdersKey }),
      ]);
    } catch (err: unknown) {
      setError(extractErrorMessage(err));
    } finally {
      setSyncOrdersLoading(false);
    }
  }, [queryClient, t]);

  const syncOrders = useCallback(() => runOrderSync(api.syncEtsyOrders), [runOrderSync]);

  /** Kredi tutarı gösterilip onay alınmadan hiçbir eski sipariş aktarılmaz. */
  const importOlderOrders = useCallback(
    () =>
      runOrderSync(async () => {
        const preview = await api.previewOlderEtsyOrders();
        const unassigned = preview.unassigned
          ? t('etsyOlderUnassigned').replace('{count}', String(preview.unassigned))
          : '';
        if (preview.importable === 0) {
          setActionSuccessMessage(`${t('etsyOlderNone')} ${unassigned}`.trim());
          return null;
        }
        const message = t('etsyOlderConfirm')
          .replaceAll('{count}', String(preview.importable))
          .replace('{credits}', String(preview.credits));
        const approved = await confirm({
          title: t('etsyOlderTitle'),
          message: `${message} ${unassigned}`.trim(),
          confirmText: t('etsyOlderImport'),
          isDestructive: false,
        });
        return approved ? api.importOlderEtsyOrders() : null;
      }),
    [confirm, runOrderSync, t],
  );

  return {
    loading,
    connections,
    error: displayError,
    setError,
    connectLoading,
    platformWebhookConfigured,
    syncListingsLoading,
    syncOrdersLoading,
    actionSuccessMessage,
    setActionSuccessMessage,
    connectEtsy,
    disconnectShop,
    syncListings,
    syncOrders,
    importOlderOrders,
  };
}
