import type { ReactNode } from 'react';
import { Ban, Edit2, Info } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { Product } from '../../types/api';
import type { SellerOrderCardActions } from '../../types/orders';
import { ORDER_STATUS } from '../../utils/constants';

const EDITABLE_STATUSES: string[] = [
  ORDER_STATUS.AWAITING,
  ORDER_STATUS.CORRECTED,
  ORDER_STATUS.BROKEN,
];

interface OrderMenuDropdownProps {
  product: Product;
  status: string;
  isBusy: boolean;
  onClose: () => void;
  actions: SellerOrderCardActions;
}

export default function OrderMenuDropdown({
  product: p,
  status,
  isBusy,
  onClose,
  actions,
}: OrderMenuDropdownProps) {
  const { t } = useSettings();
  const isEditable = EDITABLE_STATUSES.includes(status);
  const canRequestCancel = status === ORDER_STATUS.PRODUCTION && !p.cancelRequested;

  const pick = (action: () => void) => () => {
    onClose();
    action();
  };

  return (
    <div className="dropdown-menu">
      {isEditable && (
        <DropdownItem
          icon={<Edit2 size={13} className="color-accent" />}
          label={t('editBtn')}
          disabled={isBusy}
          onClick={pick(() => actions.onEdit(p))}
        />
      )}
      <DropdownItem
        icon={<Info size={13} className="color-info" />}
        label={t('btnViewTimeline')}
        onClick={pick(() => actions.onViewTimeline(p))}
      />
      {(isEditable || canRequestCancel) && (
        <>
          <div className="dropdown-divider" />
          <DropdownItem
            icon={<Ban size={13} className="color-danger" />}
            label={t(isEditable ? 'btnCancelOrder' : 'requestCancelTitle')}
            isDanger
            disabled={isBusy}
            onClick={pick(() =>
              isEditable ? actions.onCancel(p.id) : actions.onRequestCancel(p.id),
            )}
          />
        </>
      )}
    </div>
  );
}

interface DropdownItemProps {
  icon: ReactNode;
  label: string;
  isDanger?: boolean;
  disabled?: boolean;
  onClick: () => void;
}

function DropdownItem({ icon, label, isDanger, disabled, onClick }: DropdownItemProps) {
  return (
    <button
      type="button"
      disabled={disabled}
      onClick={onClick}
      className={`dropdown-menu-item ${isDanger ? 'danger' : ''}`}
    >
      {icon}
      {label}
    </button>
  );
}
