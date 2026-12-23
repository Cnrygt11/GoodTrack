import { useCallback, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { api } from '../services/apiClient';
import type { Product } from '../types/api';
import { MFR_TABS, MfrTab } from '../types/orders';
import { ORDER_STATUS } from '../utils/constants';
import useOrderList from './useOrderList';
import useOrderMutation from './useOrderMutation';
import useUnseenOrders from './useUnseenOrders';

const isMfrTab = (tab: string | null): tab is MfrTab => MFR_TABS.includes(tab as MfrTab);

/** Üretici sipariş sayfası: sekmeler, durum ilerletme, bozuk bildirimi ve iptal taleplerinin yanıtı. */
export default function useMfrOrders() {
  const { t } = useSettings();
  const confirm = useConfirm();
  const navigate = useNavigate();
  const { run, busyIds } = useOrderMutation();

  const [searchParams, setSearchParams] = useSearchParams();
  const tabParam = searchParams.get('tab');
  const activeTab: MfrTab = isMfrTab(tabParam) ? tabParam : ORDER_STATUS.AWAITING;
  const setActiveTab = useCallback(
    (tab: string) =>
      setSearchParams((prev) => {
        prev.set('tab', tab);
        return prev;
      }),
    [setSearchParams],
  );

  const list = useOrderList('mfr', activeTab);
  const unseen = useUnseenOrders(list.products, 'mfr', MFR_TABS, activeTab);

  const [brokenOrderId, setBrokenOrderId] = useState<string | null>(null);
  const [defectOrder, setDefectOrder] = useState<Product | null>(null);

  const updateStatus = (orderId: string, status: string) =>
    run({
      orderId,
      patch: { status },
      request: () => api.updateOrderStatus(orderId, status),
      successMessage: t('statusUpdatedSuccess'),
    });

  const reportBroken = async (note: string) => {
    if (!brokenOrderId) return;
    const isSaved = await run({
      orderId: brokenOrderId,
      patch: { status: ORDER_STATUS.BROKEN, defectNote: note },
      request: () => api.updateOrderStatus(brokenOrderId, ORDER_STATUS.BROKEN, note),
      successMessage: t('statusUpdatedSuccess'),
    });
    if (isSaved) setBrokenOrderId(null); // Hata olursa pencere yazılanlarla açık kalır.
  };

  const respondToCancel = async (orderId: string, approve: boolean) => {
    if (approve) {
      const accepted = await confirm({
        title: t('cancelReqApprove'),
        message: t('cancelReqApproveConfirm'),
        confirmText: t('cancelReqApprove'),
        isDestructive: true,
      });
      if (!accepted) return;
    }
    await run({
      orderId,
      patch: { cancelRequested: false, ...(approve && { status: ORDER_STATUS.CANCELLED }) },
      request: () => api.respondToOrderCancellation(orderId, approve),
      successMessage: t(approve ? 'cancelRequestApproved' : 'cancelRequestRejected'),
    });
  };

  /** Pencere listedeki bilgiyle hemen açılır; liste görseli taşımadığından fotoğraf ayrıca okunur. */
  const openDefectDetails = (order: Product) => {
    setDefectOrder(order);
    if (!order.hasDefectImage || order.defectImage) return;
    const update = (patch: Partial<Product>) =>
      setDefectOrder((current) => (current?.id === order.id ? { ...current, ...patch } : current));
    api
      .getProductById(order.id)
      .then((full) => update({ defectImage: full.defectImage }))
      .catch(() => update({ hasDefectImage: false }));
  };

  return {
    activeTab,
    setActiveTab,
    list,
    unseen,
    busyIds,
    updateStatus,
    respondToCancel,
    openTimeline: (order: Product) => navigate(`/mfr/orders/${order.id}`),
    openDefectDetails,
    defectModal: {
      isOpen: defectOrder !== null,
      onClose: () => setDefectOrder(null),
      product: defectOrder,
    },
    openBrokenReport: setBrokenOrderId,
    brokenModal: {
      isOpen: brokenOrderId !== null,
      onClose: () => setBrokenOrderId(null),
      isSaving: brokenOrderId !== null && busyIds.has(brokenOrderId),
      onSubmit: reportBroken,
    },
  };
}
