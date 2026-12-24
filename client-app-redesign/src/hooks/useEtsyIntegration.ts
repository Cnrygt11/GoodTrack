import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { ROUTES } from '../constants/routes';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { api, BASE_URL } from '../services/apiClient';
import type { Language, TranslationKey } from '../services/translations';
import type { EtsyOrderSyncResult } from '../types/api';
import { extractErrorMessage, isServerMessage } from '../utils/errorUtils';
import {
  failedShopsText,
  summarizeListingSync,
  summarizeOrderSync,
} from '../utils/etsySyncSummary';
import { catalogKeys } from './useCatalogData';
import { creditsKeys } from './useCredits';
import useEtsyShops, { etsyShopsKey } from './useEtsyShops';
import { productKeys } from './useProductsData';
import { waitingOrdersKey } from './useSellerAlert';

const webhookConfigKey = ['etsyWebhookConfig'] as const;

/** İşlemin sonucu; eşitlemede ikisi birden dolu olabilir (aktarılanlar ve aktarılamayanlar). */
interface Outcome {
  success?: string | null;
  problem?: string | null;
}

type Task = 'connect' | 'disconnect' | 'listings' | 'orders';

const FAILURE_TEXTS: Record<string, TranslationKey> = {
  denied: 'etsyConnectDenied',
  expired: 'etsyConnectExpired',
};

/** Etsy izin ekranından dönüşte sunucunun adrese eklediği sonuç. */
function readCallback(
  params: URLSearchParams,
  t: (key: TranslationKey) => string,
  language: Language,
): Outcome {
  const connected = params.get('etsy_connected');
  if (connected === 'true') return { success: t('etsyShopLinked') };
  if (connected !== 'false') return {};
  // Adres çubuğundaki metin yalnız sunucunun bilinen bir mesajıysa gösterilir.
  const message = params.get('error');
  if (message && isServerMessage(message)) {
    return { problem: extractErrorMessage(message, language) };
  }
  return { problem: t(FAILURE_TEXTS[params.get('reason') ?? ''] ?? 'etsyConnectFailed') };
}

/** Profildeki Etsy ekranı: mağaza bağlama ve kesme, katalog ve sipariş eşitleme. */
export default function useEtsyIntegration() {
  const { t, language } = useSettings();
  const confirm = useConfirm();
  const queryClient = useQueryClient();
  const { shops, state } = useEtsyShops();
  const [searchParams, setSearchParams] = useSearchParams();
  const [outcome, setOutcome] = useState(() => readCallback(searchParams, t, language));
  const [busyTask, setBusyTask] = useState<Task | null>(null);

  const webhookQuery = useQuery({
    queryKey: webhookConfigKey,
    queryFn: () => api.getEtsyWebhookConfig(),
  });

  const isCallback = searchParams.has('etsy_connected');
  useEffect(() => {
    // Sayfa yenilenince eski sonuç yeniden gösterilmesin.
    if (isCallback) setSearchParams({ tab: 'integrations' }, { replace: true });
  }, [isCallback, setSearchParams]);

  const run = async (task: Task, job: () => Promise<Outcome>) => {
    setBusyTask(task);
    setOutcome({});
    try {
      setOutcome(await job());
    } catch (err: unknown) {
      setOutcome({ problem: extractErrorMessage(err, language) });
    } finally {
      setBusyTask(null);
      // Etsy izni düştüyse sunucu bağlantıyı bu istekte kapatmış olabilir.
      void queryClient.invalidateQueries({ queryKey: etsyShopsKey });
    }
  };

  const connect = async () => {
    setBusyTask('connect');
    setOutcome({});
    try {
      const { oauthUrl } = await api.connectEtsy({
        // Etsy uygulama ayarlarında kayıtlı adresle aynı ve tam adres olmalıdır.
        callbackUrl: new URL(`${BASE_URL}/etsyauth/callback`, window.location.origin).toString(),
        frontendUrl: `${window.location.origin}${ROUTES.sellerProfile}?tab=integrations`,
      });
      window.location.assign(oauthUrl); // Sayfadan çıkılıyor; düğme beklemede kalır.
    } catch (err: unknown) {
      setOutcome({ problem: extractErrorMessage(err, language) });
      setBusyTask(null);
    }
  };

  const disconnect = async (shopId: string) => {
    const accepted = await confirm({
      title: t('removeConnectionTitle'),
      message: t('etsyDisconnectConfirm'),
      confirmText: t('disconnectConfirmBtn'),
      isDestructive: true,
    });
    if (!accepted) return;
    await run('disconnect', async () => {
      await api.disconnectEtsyShop(shopId);
      void queryClient.invalidateQueries({ queryKey: waitingOrdersKey });
      return { success: t('etsyDisconnected') };
    });
  };

  const syncListings = () =>
    run('listings', async () => {
      const result = await api.syncEtsyListings();
      void queryClient.invalidateQueries({ queryKey: catalogKeys.catalog });
      return summarizeListingSync(result, t);
    });

  const reportOrders = (result: EtsyOrderSyncResult): Outcome => {
    void queryClient.invalidateQueries({ queryKey: productKeys.products });
    // Aktarılan her sipariş bir kredi düşürür.
    void queryClient.invalidateQueries({ queryKey: creditsKeys.credits, exact: true });
    void queryClient.invalidateQueries({ queryKey: waitingOrdersKey });
    return summarizeOrderSync(result, t);
  };

  const syncOrders = () => run('orders', async () => reportOrders(await api.syncEtsyOrders()));

  /** Kredi tutarı gösterilip onay alınmadan hiçbir eski sipariş aktarılmaz. */
  const importOlderOrders = () =>
    run('orders', async () => {
      const preview = await api.previewOlderEtsyOrders();
      const unassigned = preview.unassigned
        ? t('etsyOlderUnassigned').replace('{count}', String(preview.unassigned))
        : '';
      const failedShops = failedShopsText(preview.failedShops, t);
      if (preview.importable === 0) {
        const problem = [unassigned, failedShops].filter(Boolean).join(' ') || null;
        return { success: problem ? null : t('etsyOlderNone'), problem };
      }

      const message = t('etsyOlderConfirm')
        .replaceAll('{count}', String(preview.importable))
        .replace('{credits}', String(preview.credits));
      const approved = await confirm({
        title: t('etsyOlderTitle'),
        message: [message, unassigned, failedShops].filter(Boolean).join(' '),
        confirmText: t('etsyOlderImport'),
        isDestructive: false,
      });
      return approved ? reportOrders(await api.importOlderEtsyOrders()) : {};
    });

  return {
    shops,
    state,
    outcome,
    busyTask,
    /** Sipariş bildirimleri kurulu: ödenen siparişler kendiliğinden gelir. */
    ordersArriveAutomatically: webhookQuery.data?.platformConfigured ?? false,
    connect,
    disconnect,
    syncListings,
    syncOrders,
    importOlderOrders,
  };
}
