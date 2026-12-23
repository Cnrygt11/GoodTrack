import { ORDER_STATUS } from './constants';

type OrderRole = 'seller' | 'mfr';

/** Birden çok durumu birlikte gösteren sekmeler (sunucudaki MarkProductsAsReadAsync ile aynı olmalı). */
const COMBINED_TABS: Record<OrderRole, Record<string, readonly string[]>> = {
  seller: {
    [ORDER_STATUS.AWAITING]: [ORDER_STATUS.AWAITING, ORDER_STATUS.CORRECTED],
    [ORDER_STATUS.DEFECTIVE]: [ORDER_STATUS.DEFECTIVE, ORDER_STATUS.MISSING],
  },
  mfr: {
    [ORDER_STATUS.DEFECTIVE]: [ORDER_STATUS.DEFECTIVE, ORDER_STATUS.MISSING],
  },
};

/** Siparişin efektif durumu; `status` alanı olmayan eski kayıtlarda boolean bayraklara bakılır. */
export function deriveStatus(p: {
  status?: string;
  isDefective?: boolean;
  completed?: boolean;
  isPendingApproval?: boolean;
}): string {
  return (
    p.status ||
    (p.isDefective
      ? ORDER_STATUS.DEFECTIVE
      : p.completed
        ? ORDER_STATUS.COMPLETED
        : p.isPendingApproval
          ? ORDER_STATUS.AWAITING
          : ORDER_STATUS.PRODUCTION)
  );
}

/** Sipariş, verilen rolün bu sekmesinde görünür mü? */
export function isInTab(
  order: Parameters<typeof deriveStatus>[0],
  tab: string,
  role: OrderRole,
): boolean {
  const status = deriveStatus(order);
  return (COMBINED_TABS[role][tab] ?? [tab]).includes(status);
}
