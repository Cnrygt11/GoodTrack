import { useState } from 'react';
import { Archive, Package } from 'lucide-react';
import { Link } from 'react-router-dom';
import { ROUTES } from '../../constants/routes';
import { useAuth } from '../../context/AuthContext';
import { useSettings } from '../../context/SettingsContext';
import useArchivedOrders from '../../hooks/useArchivedOrders';
import { translateUserName } from '../../services/translations';
import type { Product } from '../../types/api';
import { ORDER_STATUS, ROLES } from '../../utils/constants';
import { formatOrderDate } from '../../utils/dateFormat';
import { getStatusConfig } from '../../utils/statusConfig';
import DataStatus from '../common/DataStatus';
import Pagination from '../ui/Pagination';

/**
 * Kargolanan ve iptal edilen siparişler. 30 günden eski kayıtların görselleri ve müşteri
 * bilgileri kalıcı olarak silinmiştir; onlar "özet kayıt" olarak gösterilir.
 */
export default function ArchivePage() {
  const { t } = useSettings();
  const [page, setPage] = useState(1);
  const { orders, totalCount, totalPages, state } = useArchivedOrders(page);

  return (
    <div className="page-container archive-page">
      <h2 className="archive-title">
        <Archive size={22} />
        <span>{t('archiveTitle')}</span>
        {totalCount > 0 && (
          <span className="archive-title-count">
            ({totalCount} {t('archiveTotalCount')})
          </span>
        )}
      </h2>
      <p className="archive-description">{t('archiveDescription')}</p>

      <DataStatus state={state}>
        {orders.length === 0 ? (
          <div className="archive-empty">
            <Package size={36} />
            <p>{t('archiveEmpty')}</p>
          </div>
        ) : (
          <div className="product-list">
            {orders.map((order) => (
              <ArchivedOrder key={order.id} order={order} />
            ))}
          </div>
        )}
        <Pagination currentPage={page} totalPages={totalPages} onPageChange={setPage} />
      </DataStatus>
    </div>
  );
}

function ArchivedOrder({ order }: { order: Product }) {
  const { user } = useAuth();
  const { t, language } = useSettings();
  const isMfr = user?.role === ROLES.MFR;
  const status = getStatusConfig(order.status ?? ORDER_STATUS.SHIPPED, t, { iconSize: 11 });
  const picture = order.thumbnailImage ?? order.image;
  const quantity = order.quantity ?? 1;

  return (
    <Link
      to={`${isMfr ? ROUTES.mfrOrders : ROUTES.sellerOrders}/${order.id}`}
      className="product-card product-card--clickable"
      title={t('btnViewTimeline')}
    >
      <div className="product-thumb">
        {picture ? <img src={picture} alt="" /> : <Package size={26} />}
      </div>
      <div className="product-info">
        <div className="product-code">{order.code}</div>
        <div className="product-fields">
          <span
            className="product-field-chip product-field-chip--status"
            style={{ color: status.color, background: status.bg, borderColor: status.border }}
          >
            {status.icon} {status.label}
          </span>
          <span className="product-field-chip">
            {formatOrderDate(order.archivedAt, t('dateLocale'))}
          </span>
          {quantity > 1 && <span className="product-field-chip">x{quantity}</span>}
          <span className="product-field-chip">
            <strong>{translateUserName(isMfr ? order.sellerName : order.mfrName, language)}</strong>
          </span>
          {order.slimmedAt && (
            <span className="product-field-chip" title={t('archiveDescription')}>
              {t('archiveSummaryRecord')}
            </span>
          )}
        </div>
      </div>
    </Link>
  );
}
