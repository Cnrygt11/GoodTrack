import type { Product } from './api';

/** Satıcı sipariş listesinin sekmeleri, gösterim sırasıyla. Kargolanan ve iptal edilenler arşiv sayfasındadır. */
export const LIST_FILTER_TABS = [
  'awaiting',
  'broken',
  'production',
  'completed',
  'delivered',
  'defective',
  'to_ship',
] as const;

export type ListFilter = (typeof LIST_FILTER_TABS)[number];

/** Üretici sipariş listesinin sekmeleri, gösterim sırasıyla. */
export const MFR_TABS = [
  'awaiting',
  'corrected',
  'production',
  'completed',
  'delivered',
  'defective',
] as const;

export type MfrTab = (typeof MFR_TABS)[number];

/** Satıcı sipariş sayfasının ana bölümleri. */
export type SellerTabId = 'list' | 'create' | 'catalog';

/** Satıcı sipariş kartındaki işlemler. */
export interface SellerOrderCardActions {
  onEdit: (order: Product) => void;
  onCancel: (orderId: string) => void;
  onRequestCancel: (orderId: string) => void;
  onApprove: (orderId: string) => void;
  onReportDefect: (orderId: string, type: 'defective' | 'missing') => void;
  onShip: (orderId: string) => void;
  onViewTimeline: (order: Product) => void;
  onViewBrokenNote: (order: Product) => void;
}
