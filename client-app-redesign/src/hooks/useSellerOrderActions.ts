import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { api } from '../services/apiClient';
import { TranslationKey } from '../services/translations';
import type { Product } from '../types/api';
import { ORDER_STATUS } from '../utils/constants';
import useDefectReport from './useDefectReport';
import useOrderMutation from './useOrderMutation';

interface ConfirmedAction {
  orderId: string;
  title: TranslationKey;
  message: TranslationKey;
  confirmText: TranslationKey;
  isDestructive: boolean;
  patch: Partial<Product>;
  request: () => Promise<unknown>;
  successMessage: TranslationKey;
}

/** Satıcının sipariş üzerindeki işlemleri: iptal, iptal talebi, onay, hata bildirimi, kargo. */
export default function useSellerOrderActions() {
  const { t } = useSettings();
  const confirm = useConfirm();
  const mutation = useOrderMutation();
  const defectReport = useDefectReport(mutation);

  const confirmAndRun = async (action: ConfirmedAction) => {
    const accepted = await confirm({
      title: t(action.title),
      message: t(action.message),
      confirmText: t(action.confirmText),
      isDestructive: action.isDestructive,
    });
    if (!accepted) return;
    await mutation.run({
      orderId: action.orderId,
      patch: action.patch,
      request: action.request,
      successMessage: t(action.successMessage),
    });
  };

  return {
    busyIds: mutation.busyIds,
    defectModal: defectReport.modal,
    reportDefect: defectReport.open,
    cancelOrder: (orderId: string) =>
      confirmAndRun({
        orderId,
        title: 'cancelOrderTitle',
        message: 'cancelOrderConfirm',
        confirmText: 'cancelBtn',
        isDestructive: true,
        patch: { status: ORDER_STATUS.CANCELLED },
        request: () => api.updateOrderStatus(orderId, ORDER_STATUS.CANCELLED),
        successMessage: 'statusUpdatedSuccess',
      }),
    requestCancel: (orderId: string) =>
      confirmAndRun({
        orderId,
        title: 'requestCancelTitle',
        message: 'requestCancelConfirm',
        confirmText: 'sendRequestBtn',
        isDestructive: true,
        patch: { cancelRequested: true },
        request: () => api.requestOrderCancellation(orderId),
        successMessage: 'cancelRequestSent',
      }),
    approveOrder: (orderId: string) =>
      confirmAndRun({
        orderId,
        title: 'verifyOrderTitle',
        message: 'verifyOrderConfirm',
        confirmText: 'approveBtn',
        isDestructive: false,
        patch: { status: ORDER_STATUS.TO_SHIP },
        request: () => api.updateOrderStatus(orderId, ORDER_STATUS.TO_SHIP),
        successMessage: 'statusUpdatedSuccess',
      }),
    shipOrder: (orderId: string) =>
      confirmAndRun({
        orderId,
        title: 'shipOrderTitle',
        message: 'shipOrderConfirm',
        confirmText: 'btnMarkShipped',
        isDestructive: false,
        patch: { status: ORDER_STATUS.SHIPPED },
        request: () => api.updateOrderStatus(orderId, ORDER_STATUS.SHIPPED),
        successMessage: 'statusUpdatedSuccess',
      }),
  };
}
