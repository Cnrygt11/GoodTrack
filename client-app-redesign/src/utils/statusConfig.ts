import React from 'react';
import {
  AlertTriangle,
  Archive,
  Ban,
  CheckCircle2,
  Clock,
  type LucideIcon,
  Package,
  Send,
  XCircle,
} from 'lucide-react';
import { TranslationKey } from '../services/translations';
import { ORDER_STATUS, ROLES } from './constants';
import type { OrderRole } from './orderStatus';

export interface StatusConfig {
  /** Durumun renklerini taşıyan sınıf (styles/status.css). */
  toneClass: string;
  icon: React.ReactNode;
  label: string;
}

interface StatusView {
  Icon: LucideIcon;
  label: TranslationKey;
  /** Sorun nedeniyle yeniden üretilen siparişte kullanılan ad. */
  reproductionLabel?: TranslationKey;
}

const STATUS_VIEWS: Record<string, StatusView | undefined> = {
  [ORDER_STATUS.AWAITING]: { Icon: Clock, label: 'statusPendingApproval' },
  [ORDER_STATUS.CORRECTED]: { Icon: Clock, label: 'statusCorrected' },
  [ORDER_STATUS.BROKEN]: { Icon: AlertTriangle, label: 'statusBroken' },
  [ORDER_STATUS.PRODUCTION]: {
    Icon: Clock,
    label: 'statusInProduction',
    reproductionLabel: 'statusReproduction',
  },
  [ORDER_STATUS.COMPLETED]: {
    Icon: CheckCircle2,
    label: 'statusCompleted',
    reproductionLabel: 'statusReproductionCompleted',
  },
  [ORDER_STATUS.DELIVERED]: {
    Icon: CheckCircle2,
    label: 'statusDelivered',
    reproductionLabel: 'statusReproductionDelivered',
  },
  [ORDER_STATUS.DEFECTIVE]: { Icon: XCircle, label: 'statusDefective' },
  [ORDER_STATUS.MISSING]: { Icon: AlertTriangle, label: 'statusMissing' },
  [ORDER_STATUS.TO_SHIP]: { Icon: Send, label: 'statusToShip' },
  [ORDER_STATUS.SHIPPED]: { Icon: Archive, label: 'statusShipped' },
  [ORDER_STATUS.CANCELLED]: { Icon: Ban, label: 'statusCancelled' },
};

interface StatusOptions {
  iconSize?: number;
  role?: OrderRole;
  isReproduction?: boolean;
}

/** Sipariş durumunun rengi, simgesi ve adı. Üretici, teslim ettikten sonraki adımları görmez. */
export function getStatusConfig(
  status: string,
  t: (key: TranslationKey) => string,
  { iconSize = 11, role = 'seller', isReproduction = false }: StatusOptions = {},
): StatusConfig {
  const isPastDelivery = status === ORDER_STATUS.TO_SHIP || status === ORDER_STATUS.SHIPPED;
  const shownStatus = role === ROLES.MFR && isPastDelivery ? ORDER_STATUS.DELIVERED : status;
  const view = STATUS_VIEWS[shownStatus];

  if (!view) {
    return {
      toneClass: 'status-tone--unknown',
      icon: React.createElement(Package, { size: iconSize }),
      label: status,
    };
  }

  const label = (isReproduction && view.reproductionLabel) || view.label;
  const isMfrProduction = role === ROLES.MFR && shownStatus === ORDER_STATUS.PRODUCTION;
  return {
    toneClass: `status-tone--${isMfrProduction ? 'mfr-production' : shownStatus}`,
    icon: React.createElement(view.Icon, { size: iconSize }),
    label: t(label),
  };
}
