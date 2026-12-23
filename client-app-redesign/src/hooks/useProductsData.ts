import { useCallback } from 'react';
import { useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { api, Product } from '../services/apiClient';
import { isInTab } from '../utils/orderStatus';
import { toDataState } from '../utils/dataState';

/** React Query anahtarı: siparişler (products). */
export const productKeys = {
  products: ['products'] as const,
};

/** Sabit referans: veri yokken her çizimde yeni dizi oluşması hesaplanan listeleri boşuna yeniletir. */
const NO_PRODUCTS: Product[] = [];

export function useProductsQuery() {
  const { user } = useAuth();
  const query = useQuery({
    queryKey: productKeys.products,
    queryFn: () => api.getProducts(),
    enabled: !!user,
  });
  return { products: query.data ?? NO_PRODUCTS, state: toDataState(query) };
}

type UpdateList = (old: Product[]) => Product[];

/** Liste henüz yüklenmediyse dokunmaz; aksi halde tek siparişlik eksik bir liste oluşurdu. */
function updateProducts(queryClient: QueryClient, update: UpdateList) {
  queryClient.setQueryData<Product[]>(productKeys.products, (old) => old && update(old));
}

/** Siparişi listede günceller, listede yoksa ekler. */
export function upsertProduct(queryClient: QueryClient, order: Product) {
  updateProducts(queryClient, (old) =>
    old.some((p) => p.id === order.id)
      ? old.map((p) => (p.id === order.id ? order : p))
      : [...old, order],
  );
}

export function removeProduct(queryClient: QueryClient, orderId: string) {
  updateProducts(queryClient, (old) => old.filter((p) => p.id !== orderId));
}

/** Siparişin yalnız verilen alanlarını değiştirir. */
export function patchProduct(queryClient: QueryClient, orderId: string, patch: Partial<Product>) {
  updateProducts(queryClient, (old) => old.map((p) => (p.id === orderId ? { ...p, ...patch } : p)));
}

/** Sekmedeki siparişleri önce ekranda, ardından sunucuda okundu işaretler. */
export function useMarkTabAsRead() {
  const queryClient = useQueryClient();
  return useCallback(
    (tab: string, role: 'seller' | 'mfr') => {
      const readFlag = role === 'seller' ? { isReadBySeller: true } : { isReadByMfr: true };
      updateProducts(queryClient, (old) =>
        old.map((p) => (isInTab(p, tab, role) ? { ...p, ...readFlag } : p)),
      );
      api.markStatusAsRead(tab).catch((err: unknown) => {
        // Okundu bilgisi işi etkilemez; sonraki açılışta yeniden denenir.
        console.error(`Failed to mark status ${tab} as read:`, err);
      });
    },
    [queryClient],
  );
}
