import { useQuery } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { api } from '../services/apiClient';
import type { EtsyConnectionInfo } from '../types/api';
import { ROLES } from '../utils/constants';
import { toDataState } from '../utils/dataState';

export const etsyShopsKey = ['etsyShops'] as const;

const NO_SHOPS: EtsyConnectionInfo[] = [];

/** Satıcının bağladığı Etsy mağazaları. Etsy izni düşen mağaza `isActive: false` gelir. */
export default function useEtsyShops() {
  const { user } = useAuth();
  const query = useQuery({
    queryKey: etsyShopsKey,
    queryFn: () => api.getEtsyConnections(),
    enabled: user?.role === ROLES.SELLER,
  });
  return { shops: query.data ?? NO_SHOPS, state: toDataState(query) };
}
