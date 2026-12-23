import { useRef, useState } from 'react';
import { MoreVertical, Package } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useDismiss from '../../hooks/useDismiss';
import { useOrderLightbox } from '../../hooks/useOrderLightbox';
import type { Product } from '../../types/api';
import type { SellerOrderCardActions } from '../../types/orders';
import { deriveStatus } from '../../utils/orderStatus';
import { getStatusConfig } from '../../utils/statusConfig';
import Lightbox from '../ui/Lightbox';
import OrderActionsBar from './OrderActionsBar';
import OrderDetailsPreview from './OrderDetailsPreview';
import OrderMenuDropdown from './OrderMenuDropdown';

interface SellerOrderCardProps {
  product: Product;
  isUnseen: boolean;
  onMarkSeen: (orderId: string) => void;
  /** Bu siparişte bir işlem sürüyor; düğmeleri beklemeye alınır. */
  isBusy: boolean;
  actions: SellerOrderCardActions;
}

export default function SellerOrderCard({
  product: p,
  isUnseen,
  onMarkSeen,
  isBusy,
  actions,
}: SellerOrderCardProps) {
  const { t } = useSettings();
  const { isLightboxOpen, setIsLightboxOpen, fullImage, thumb, openLightbox } = useOrderLightbox(p);
  const [isMenuOpen, setIsMenuOpen] = useState(false);
  const menuRef = useRef<HTMLDivElement>(null);
  useDismiss(isMenuOpen, () => setIsMenuOpen(false), menuRef);

  const status = deriveStatus(p);
  const statusConfig = getStatusConfig(status, t, {
    iconSize: 11,
    role: 'seller',
    isReproduction: p.isReproduction,
  });

  return (
    <div className={`seller-order-card status-${status} ${isMenuOpen ? 'dropdown-open' : ''}`}>
      <div className="seller-order-card-accent-bar" />

      {isUnseen && (
        <button
          type="button"
          className="seller-order-card-unseen-dot"
          title={t('unseenDotTitle')}
          aria-label={t('unseenDotTitle')}
          onClick={() => onMarkSeen(p.id)}
        />
      )}

      <div className="seller-order-card-content">
        <div
          onClick={thumb ? openLightbox : undefined}
          className={`seller-order-card-thumb ${thumb ? 'clickable' : ''}`}
          title={thumb ? t('clickToInspectDetails') : undefined}
        >
          {thumb ? <img src={thumb} alt={t('productImage')} /> : <Package size={28} />}
        </div>

        <OrderDetailsPreview
          product={p}
          status={status}
          statusConfig={statusConfig}
          onViewTimeline={actions.onViewTimeline}
          onViewBrokenNote={actions.onViewBrokenNote}
        />

        <div className="seller-order-card-dropdown-wrapper" ref={menuRef}>
          <button
            type="button"
            className="icon-btn"
            aria-label={t('orderMenuLabel')}
            aria-expanded={isMenuOpen}
            onClick={() => setIsMenuOpen((open) => !open)}
          >
            <MoreVertical size={16} />
          </button>
          {isMenuOpen && (
            <OrderMenuDropdown
              product={p}
              status={status}
              isBusy={isBusy}
              onClose={() => setIsMenuOpen(false)}
              actions={actions}
            />
          )}
        </div>
      </div>

      <OrderActionsBar product={p} status={status} isBusy={isBusy} actions={actions} />

      {thumb && (
        <Lightbox
          isOpen={isLightboxOpen}
          src={fullImage ?? thumb}
          onClose={() => setIsLightboxOpen(false)}
          altText={p.code}
        />
      )}
    </div>
  );
}
