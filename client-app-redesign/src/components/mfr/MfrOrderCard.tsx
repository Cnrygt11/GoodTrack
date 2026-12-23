import {
  Package,
  CheckCircle2,
  Info,
  Calendar,
  Tag,
  Ruler,
  User,
  AlertTriangle,
  Layers,
  ShoppingBag,
} from 'lucide-react';
import { Product } from '../../services/apiClient';
import { getStatusConfig, getMfrCardAccentColor } from '../../utils/statusConfig';
import { formatOrderDate, formatOrderTime } from '../../utils/dateFormat';
import { useOrderLightbox } from '../../hooks/useOrderLightbox';
import OrderActionButton from '../orders/OrderActionButton';
import Lightbox from '../ui/Lightbox';
import { translateFieldName, translateUserName } from '../../services/translations';
import { useSettings } from '../../context/SettingsContext';
import { ORDER_STATUS } from '../../utils/constants';
import { deriveStatus } from '../../utils/orderStatus';

/** Üreticiden işlem beklenen durumlar. */
const ACTION_BAR_STATUSES: string[] = [
  ORDER_STATUS.AWAITING,
  ORDER_STATUS.CORRECTED,
  ORDER_STATUS.PRODUCTION,
  ORDER_STATUS.COMPLETED,
  ORDER_STATUS.DEFECTIVE,
  ORDER_STATUS.MISSING,
];

interface MfrOrderCardProps {
  product: Product;
  isUnseen: boolean;
  onMarkSeen: (orderId: string) => void;
  /** Bu siparişte bir işlem sürüyor; düğmeleri beklemeye alınır. */
  isBusy: boolean;
  onUpdateStatus: (orderId: string, status: string) => void;
  onReportBroken: (orderId: string) => void;
  onOpenDefectDetails: (product: Product) => void;
  onOpenTimeline: (product: Product) => void;
  onRespondCancel: (orderId: string, approve: boolean) => void;
}

export default function MfrOrderCard({
  product: p,
  isUnseen,
  onMarkSeen,
  isBusy,
  onUpdateStatus,
  onReportBroken,
  onOpenDefectDetails,
  onOpenTimeline,
  onRespondCancel,
}: MfrOrderCardProps) {
  const { t, language } = useSettings();
  const { isLightboxOpen, setIsLightboxOpen, fullImage, thumb, openLightbox } = useOrderLightbox(p);

  const dateStr = formatOrderDate(p.createdAt, t('dateLocale'));
  const timeStr = formatOrderTime(p.createdAt, t('dateLocale'));

  const status = deriveStatus(p);
  const sc = getStatusConfig(status, t, {
    iconSize: 11,
    role: 'mfr',
    isReproduction: p.isReproduction,
  });
  const accentColor = getMfrCardAccentColor(status);

  const hasActionBar = ACTION_BAR_STATUSES.includes(status);

  return (
    <div className="mfr-theme moc-card">
      {/* Colored left accent bar — color is dynamic, inline kept intentionally */}
      <div className="moc-accent-bar" style={{ background: accentColor }} />

      {/* Unseen dot — color is dynamic */}
      {isUnseen && (
        <button
          type="button"
          className="moc-unseen-dot"
          style={{ background: sc.color, boxShadow: `0 0 8px ${sc.color}` }}
          title={t('unseenDotTitle')}
          aria-label={t('unseenDotTitle')}
          onClick={() => onMarkSeen(p.id)}
        />
      )}

      {/* Main body */}
      <div className="moc-body">
        {/* Thumbnail */}
        <div
          className={`moc-thumb${thumb ? ' moc-thumb--clickable' : ''}`}
          onClick={thumb ? openLightbox : undefined}
          title={thumb ? t('clickToInspectDetails') : undefined}
        >
          {thumb ? <img src={thumb} alt={t('productImage')} /> : <Package size={28} />}
        </div>

        {/* Info column */}
        <div className="moc-info">
          {/* Code + Status badge */}
          <div className="moc-title-row">
            <span className="moc-code">{p.code}</span>
            {p.etsyReceiptId && (
              <span
                className="order-etsy-badge"
                title={`${t('etsyOrderNoLabel')}: ${p.etsyReceiptId}`}
              >
                <ShoppingBag size={11} />
                {t('etsyOrderNoLabel')}: {p.etsyReceiptId}
              </span>
            )}
            {(p.quantity ?? 1) > 1 && (
              <span className="order-qty-badge" title={`${t('quantityLabel')}: ${p.quantity}`}>
                <Layers size={11} />
                {t('quantityLabel')}: {p.quantity}
              </span>
            )}
            {/* bg/border/color are dynamic — minimal inline kept */}
            <span
              className="moc-status-badge"
              style={{ background: sc.bg, border: `1px solid ${sc.border}`, color: sc.color }}
            >
              {sc.icon} {sc.label}
            </span>
            {p.cancelRequested && (
              <span className="moc-status-badge moc-status-badge--cancel">
                {t('cancelRequestPending')}
              </span>
            )}
          </div>

          {/* Chips */}
          <div className="moc-chips">
            {p.text && (
              <span className="order-chip">
                <Tag size={10} />
                <strong>{t('textLabel')}:</strong> {p.text}
              </span>
            )}
            {p.length && (
              <span className="order-chip">
                <Ruler size={10} />
                <strong>{t('lengthLabel')}:</strong> {p.length} {t('inchSuffix')}
              </span>
            )}
            {p.sellerName && (
              <span className="moc-chip--seller">
                <User size={10} />
                <strong>{t('sellerLabel')}:</strong> {translateUserName(p.sellerName, language)}
              </span>
            )}
            {Object.entries(p.extras || {}).map(([key, item]) => {
              if (!item.value) return null;
              return (
                <span key={key} className="order-chip">
                  <strong>{translateFieldName(item.name, language)}:</strong> {item.value}
                </span>
              );
            })}
          </div>

          {/* Dates + Timeline link */}
          <div className="moc-meta-row">
            <span className="moc-date-span">
              <Calendar size={11} />
              {t('sentDateLabel')}:{' '}
              <strong>
                {dateStr} {timeStr}
              </strong>
            </span>
            {p.completedAt && (
              <span className="moc-completed-span">
                <CheckCircle2 size={11} />
                {t('completedDateLabel')}:{' '}
                <strong>
                  {new Date(p.completedAt).toLocaleDateString(t('dateLocale'), {
                    day: '2-digit',
                    month: 'short',
                  })}
                </strong>
              </span>
            )}
            <button type="button" className="timeline-link" onClick={() => onOpenTimeline(p)}>
              <Info size={11} />
              {t('btnViewTimeline')}
            </button>
          </div>
        </div>
      </div>

      {/* Action bar */}
      {hasActionBar && (
        <div className="order-action-bar">
          {p.cancelRequested ? (
            <div className="moc-cancel-actions">
              <div className="moc-cancel-warning">
                <AlertTriangle size={14} />
                {t('sellerRequestedCancellation')}
              </div>
              <div className="moc-cancel-buttons">
                <OrderActionButton
                  kind="correct"
                  disabled={isBusy}
                  onClick={() => onRespondCancel(p.id, true)}
                >
                  {t('cancelReqApprove')}
                </OrderActionButton>
                <OrderActionButton
                  kind="defective"
                  disabled={isBusy}
                  onClick={() => onRespondCancel(p.id, false)}
                >
                  {t('cancelReqReject')}
                </OrderActionButton>
              </div>
            </div>
          ) : (
            <>
              {(status === ORDER_STATUS.AWAITING || status === ORDER_STATUS.CORRECTED) && (
                <>
                  <OrderActionButton
                    kind="start"
                    disabled={isBusy}
                    onClick={() => onUpdateStatus(p.id, ORDER_STATUS.PRODUCTION)}
                  >
                    {t('btnApproveProduction')}
                  </OrderActionButton>
                  <OrderActionButton
                    kind="defective"
                    disabled={isBusy}
                    onClick={() => onReportBroken(p.id)}
                  >
                    {t('btnMarkBroken')}
                  </OrderActionButton>
                </>
              )}
              {status === ORDER_STATUS.PRODUCTION && (
                <OrderActionButton
                  kind="correct"
                  disabled={isBusy}
                  onClick={() => onUpdateStatus(p.id, ORDER_STATUS.COMPLETED)}
                  isWide
                >
                  {t('btnFinishProduction')}
                </OrderActionButton>
              )}
              {status === ORDER_STATUS.COMPLETED && (
                <OrderActionButton
                  kind="deliver"
                  disabled={isBusy}
                  onClick={() => onUpdateStatus(p.id, ORDER_STATUS.DELIVERED)}
                  isWide
                >
                  {t('btnDeliver')}
                </OrderActionButton>
              )}
              {(status === ORDER_STATUS.DEFECTIVE || status === ORDER_STATUS.MISSING) && (
                <>
                  <OrderActionButton kind="plain" onClick={() => onOpenDefectDetails(p)}>
                    {t('btnDetails')}
                  </OrderActionButton>
                  <OrderActionButton
                    kind="start"
                    disabled={isBusy}
                    onClick={() => onUpdateStatus(p.id, ORDER_STATUS.PRODUCTION)}
                  >
                    {t('btnReproduce')}
                  </OrderActionButton>
                  <OrderActionButton
                    kind="correct"
                    disabled={isBusy}
                    onClick={() => onUpdateStatus(p.id, ORDER_STATUS.DELIVERED)}
                  >
                    {t('btnDeliverFixed')}
                  </OrderActionButton>
                </>
              )}
            </>
          )}
        </div>
      )}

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
