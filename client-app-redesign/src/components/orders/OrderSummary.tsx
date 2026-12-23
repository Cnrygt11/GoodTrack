import type { ReactNode } from 'react';
import {
  Calendar,
  CheckCircle2,
  Factory,
  Hash,
  Info,
  Layers,
  MapPin,
  Package,
  Ruler,
  Store,
  Tag,
  User,
} from 'lucide-react';
import { useAuth } from '../../context/AuthContext';
import { useSettings } from '../../context/SettingsContext';
import { translateFieldName, translateUserName } from '../../services/translations';
import type { Product } from '../../types/api';
import { ROLES } from '../../utils/constants';
import { formatOrderDate, formatOrderTime } from '../../utils/dateFormat';
import { deriveStatus } from '../../utils/orderStatus';
import { getStatusConfig } from '../../utils/statusConfig';

/** Siparişin görseli, özellikleri, tarihleri ve varsa bildirilen sorun. */
export default function OrderSummary({ order }: { order: Product }) {
  const { user } = useAuth();
  const { t, language } = useSettings();
  const locale = t('dateLocale');
  const picture = order.image ?? order.thumbnailImage;
  const status = getStatusConfig(deriveStatus(order), t, {
    iconSize: 12,
    role: user?.role === ROLES.MFR ? 'mfr' : 'seller',
    isReproduction: order.isReproduction,
  });
  const extras = Object.entries(order.extras ?? {}).filter(([, field]) => field.value);

  return (
    <div className="card order-detail-left-col">
      <div className="order-detail-header-row">
        <h2 className="order-detail-code-title">{order.code}</h2>
        <span
          className="order-detail-status-badge"
          style={{ background: status.bg, borderColor: status.border, color: status.color }}
        >
          {status.icon} {status.label}
        </span>
        {order.cancelRequested && (
          <span className="order-detail-status-badge order-detail-status-badge--danger">
            {t('cancelRequestPending')}
          </span>
        )}
      </div>

      <div className="order-detail-image-preview">
        {picture ? (
          <img src={picture} alt={t('productImage')} />
        ) : (
          <Package size={64} className="order-detail-image-fallback" />
        )}
      </div>

      {order.defectNote && (
        <div className="order-detail-defect-box">
          <div className="order-detail-defect-header">
            <Info size={14} />
            {t('reportedProblemLabel')}
          </div>
          <p className="order-detail-defect-text">{order.defectNote}</p>
          {order.defectImage && (
            <img
              className="order-detail-defect-image"
              src={order.defectImage}
              alt={t('defectPhoto')}
            />
          )}
        </div>
      )}

      <div className="order-detail-specs-stack">
        <h4>{t('orderSpecifications')}</h4>
        <SpecRow
          icon={<Layers size={13} />}
          label={t('quantityLabel')}
          value={order.quantity ?? 1}
        />
        <SpecRow icon={<Tag size={13} />} label={t('textLabel')} value={order.text} />
        <SpecRow
          icon={<Ruler size={13} />}
          label={t('lengthLabel')}
          value={order.length && `${order.length} ${t('inchSuffix')}`}
        />
        {extras.map(([id, field]) => (
          <SpecRow key={id} label={translateFieldName(field.name, language)} value={field.value} />
        ))}
        <SpecRow
          icon={<Store size={13} />}
          label={t('sellerLabel')}
          value={translateUserName(order.sellerName, language)}
        />
        <SpecRow
          icon={<Factory size={13} />}
          label={t('mfrLabel')}
          value={translateUserName(order.mfrName, language)}
        />
        <SpecRow
          icon={<Hash size={13} />}
          label={t('etsyOrderNoLabel')}
          value={order.etsyReceiptId}
        />
        {/* Müşteri bilgisi yalnız satıcının yanıtında bulunur. */}
        <SpecRow icon={<User size={13} />} label={t('customerLabel')} value={order.customerName} />
        <SpecRow
          icon={<MapPin size={13} />}
          label={t('addressLabel')}
          value={order.shippingAddress}
        />
      </div>

      <div className="order-detail-specs-stack">
        <h4>{t('orderChronology')}</h4>
        <SpecRow
          icon={<Calendar size={13} />}
          label={t('sentDateLabel')}
          value={`${formatOrderDate(order.createdAt, locale)} ${formatOrderTime(order.createdAt, locale)}`}
        />
        <SpecRow
          icon={<CheckCircle2 size={13} />}
          label={t('completedDateLabel')}
          value={order.completedAt && formatOrderDate(order.completedAt, locale)}
        />
      </div>
    </div>
  );
}

interface SpecRowProps {
  icon?: ReactNode;
  label: string;
  value: string | number | null | undefined;
}

/** Değeri olmayan bilgi satır olarak gösterilmez. */
function SpecRow({ icon, label, value }: SpecRowProps) {
  if (!value) return null;
  return (
    <div className="order-detail-spec-row">
      <span className="order-detail-spec-label">
        {icon}
        {label}
      </span>
      <span className="order-detail-spec-val">{value}</span>
    </div>
  );
}
