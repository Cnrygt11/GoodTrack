import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { api } from '../services/apiClient';
import { useCatalogProducts } from './useCatalogData';
import { useConnectionsQuery } from './useConnectionsData';
import useCredits from './useCredits';
import useEtsyShops from './useEtsyShops';

export const waitingOrdersKey = ['etsyWaitingOrders'] as const;

export type SellerAlert =
  | { kind: 'etsyBroken'; shopName: string }
  | { kind: 'waitingOrders'; count: number; canSync: boolean }
  | { kind: 'empty' }
  | { kind: 'unassigned'; count: number }
  | { kind: 'low'; balance: number };

/** İşi durdurmayan uyarılar; oturum boyunca kapatılabilir. */
type DismissibleKind = 'unassigned' | 'low';

/**
 * Satıcıya gösterilecek tek uyarıyı seçer. Sıra önem sırasıdır: önce sipariş akışını durduranlar
 * (kopan Etsy bağlantısı, kredi bekleyen siparişler, biten kredi), sonra kapatılabilen hatırlatmalar.
 */
export default function useSellerAlert() {
  const { user } = useAuth();
  const { balance, isLow, isLoaded, isPaidPlan } = useCredits();
  const { shops } = useEtsyShops();
  const hasActiveShop = shops.some((shop) => shop.isActive);
  const { catalogProducts } = useCatalogProducts({ enabled: hasActiveShop });
  const { connections, state: connectionsState } = useConnectionsQuery();
  const waitingQuery = useQuery({
    queryKey: waitingOrdersKey,
    queryFn: () => api.getOrdersWaitingForCredits(),
    enabled: user !== null,
  });
  const [dismissed, setDismissed] = useState<DismissibleKind[]>([]);

  const storageKey = (kind: DismissibleKind) => `sellerAlertDismissed_${kind}_${user?.userId}`;
  const isDismissed = (kind: DismissibleKind) =>
    dismissed.includes(kind) || sessionStorage.getItem(storageKey(kind)) !== null;
  const dismiss = (kind: DismissibleKind) => {
    sessionStorage.setItem(storageKey(kind), '1');
    setDismissed((prev) => [...prev, kind]);
  };

  const selectAlert = (): SellerAlert | null => {
    if (!isLoaded) return null;
    const brokenShop = shops.find((shop) => !shop.isActive);
    if (isPaidPlan && brokenShop) return { kind: 'etsyBroken', shopName: brokenShop.shopName };

    const waiting = waitingQuery.data ?? 0;
    if (waiting > 0) return { kind: 'waitingOrders', count: waiting, canSync: balance > 0 };
    if (balance <= 0) return { kind: 'empty' };

    const areConnectionsKnown = !connectionsState.isLoading && !connectionsState.error;
    if (isPaidPlan && hasActiveShop && areConnectionsKnown && !isDismissed('unassigned')) {
      const count = catalogProducts.filter(
        (product) =>
          product.extras?.etsy_listing_id && !connections.some((c) => c.id === product.mfrId),
      ).length;
      if (count > 0) return { kind: 'unassigned', count };
    }
    if (isLow && !isDismissed('low')) return { kind: 'low', balance };
    return null;
  };

  return { alert: selectAlert(), dismiss };
}
