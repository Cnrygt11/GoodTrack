import { useCallback } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { api, CatalogProduct, ExtraFieldDef } from '../services/apiClient';
import { ROLES } from '../utils/constants';
import { toDataState } from '../utils/dataState';

export const catalogKeys = {
  catalog: ['catalog'] as const,
  extraFields: ['extraFields'] as const,
};

const NO_PRODUCTS: CatalogProduct[] = [];
const NO_FIELDS: ExtraFieldDef[] = [];

/** Satıcının kataloğu; `enabled: false` ile yalnız gerektiğinde istenir. */
export function useCatalogProducts({ enabled = true }: { enabled?: boolean } = {}) {
  const { user } = useAuth();
  const query = useQuery({
    queryKey: catalogKeys.catalog,
    queryFn: () => api.getCatalog(),
    enabled: enabled && user?.role === ROLES.SELLER,
  });
  return { catalogProducts: query.data ?? NO_PRODUCTS, state: toDataState(query) };
}

/** Satıcının kendi tanımladığı sipariş alanları. */
export function useExtraFieldDefs() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const query = useQuery({
    queryKey: catalogKeys.extraFields,
    queryFn: () => api.getFields(),
    enabled: user?.role === ROLES.SELLER,
  });
  const loadExtraFields = useCallback(
    () => queryClient.invalidateQueries({ queryKey: catalogKeys.extraFields }),
    [queryClient],
  );
  return { extraFieldDefs: query.data ?? NO_FIELDS, state: toDataState(query), loadExtraFields };
}
