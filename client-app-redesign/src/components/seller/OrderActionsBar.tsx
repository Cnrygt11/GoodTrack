import type { ReactNode } from 'react';
import { Send } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { Product } from '../../types/api';
import type { SellerOrderCardActions } from '../../types/orders';
import { ORDER_STATUS } from '../../utils/constants';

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
        <ActionBtn type="correct" disabled={isBusy} onClick={() => actions.onApprove(p.id)}>
          {t('btnVerifyCorrect')}
        </ActionBtn>
        <ActionBtn
          type="defective"
          disabled={isBusy}
          onClick={() => actions.onReportDefect(p.id, 'defective')}
        >
          {t('btnVerifyDefective')}
        </ActionBtn>
        <ActionBtn
          type="missing"
          disabled={isBusy}
          onClick={() => actions.onReportDefect(p.id, 'missing')}
        >
          {t('btnVerifyMissing')}
        </ActionBtn>
      </div>
    );
  }
  if (status === ORDER_STATUS.TO_SHIP) {
    return (
      <div className="order-action-bar">
        <ActionBtn type="ship" disabled={isBusy} onClick={() => actions.onShip(p.id)}>
          <Send size={12} />
          {t('btnMarkShipped')}
        </ActionBtn>
      </div>
    );
  }
  return null;
}

interface ActionBtnProps {
  type: 'correct' | 'defective' | 'missing' | 'ship';
  disabled: boolean;
  onClick: () => void;
  children: ReactNode;
}

function ActionBtn({ type, disabled, onClick, children }: ActionBtnProps) {
  const width = type === 'ship' ? 'action-btn--full' : '';
  return (
    <button
      type="button"
      disabled={disabled}
      onClick={onClick}
      className={`action-btn action-btn--${type} ${width}`}
    >
      {children}
    </button>
  );
}
