import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { api } from '../services/apiClient';
import useCredits from './useCredits';

export const waitingOrdersKey = ['etsyWaitingOrders'] as const;

export type CreditAlert =
  | { kind: 'waitingOrders'; count: number; canSync: boolean }
  | { kind: 'empty' }
  | { kind: 'low'; balance: number };

const DISMISSED_KEY = 'creditAlertDismissed';

/**
 * Satıcıya gösterilecek tek kredi uyarısını seçer: önce aktarılamayan Etsy siparişleri, sonra biten,
 * sonra azalan kredi. Yalnız "azaldı" uyarısı kapatılabilir; diğerleri işi durdurur.
 */
export default function useCreditAlert() {
  const { user } = useAuth();
  const { balance, isLow, isLoaded } = useCredits();
  const isSeller = user?.role === 'seller';
  const userKey = user?.username ?? '';
  const [dismissedBy, setDismissedBy] = useState(() => sessionStorage.getItem(DISMISSED_KEY));

  const waitingQuery = useQuery({
    queryKey: waitingOrdersKey,
    queryFn: () => api.getOrdersWaitingForCredits(),
    enabled: isSeller,
  });
  const waiting = waitingQuery.data ?? 0;

  const dismiss = () => {
    sessionStorage.setItem(DISMISSED_KEY, userKey);
    setDismissedBy(userKey);
  };

  let alert: CreditAlert | null = null;
  if (isSeller && isLoaded) {
    if (waiting > 0) alert = { kind: 'waitingOrders', count: waiting, canSync: balance > 0 };
    else if (balance <= 0) alert = { kind: 'empty' };
    else if (isLow && dismissedBy !== userKey) alert = { kind: 'low', balance };
  }

  return { alert, dismiss };
}
