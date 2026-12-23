import { Send } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { Product } from '../../types/api';
import type { SellerOrderCardActions } from '../../types/orders';
import { ORDER_STATUS } from '../../utils/constants';
import OrderActionButton from '../orders/OrderActionButton';

interface OrderActionsBarProps {
  product: Product;
  status: string;
  isBusy: boolean;
  actions: SellerOrderCardActions;
}

/** Siparişin durumuna göre satıcıdan beklenen işlem; işlem yoksa çubuk görünmez. */
export default function OrderActionsBar({
  product: p,
  status,
  isBusy,
  actions,
}: OrderActionsBarProps) {
  const { t } = useSettings();

  if (status === ORDER_STATUS.DELIVERED) {
    return (
      <div className="order-action-bar">
        <OrderActionButton kind="correct" disabled={isBusy} onClick={() => actions.onApprove(p.id)}>
          {t('btnVerifyCorrect')}
        </OrderActionButton>
        <OrderActionButton
          kind="defective"
          disabled={isBusy}
          onClick={() => actions.onReportDefect(p.id, 'defective')}
        >
          {t('btnVerifyDefective')}
        </OrderActionButton>
        <OrderActionButton
          kind="missing"
          disabled={isBusy}
          onClick={() => actions.onReportDefect(p.id, 'missing')}
        >
          {t('btnVerifyMissing')}
        </OrderActionButton>
      </div>
    );
  }
  if (status === ORDER_STATUS.TO_SHIP) {
    return (
      <div className="order-action-bar">
        <OrderActionButton
          kind="ship"
          isWide
          disabled={isBusy}
          onClick={() => actions.onShip(p.id)}
        >
          <Send size={12} />
          {t('btnMarkShipped')}
        </OrderActionButton>
      </div>
    );
  }
  return null;
}
