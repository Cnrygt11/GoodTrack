import { ArrowLeft } from 'lucide-react';
import { useParams } from 'react-router-dom';
import { useSettings } from '../../context/SettingsContext';
import useGoBack from '../../hooks/useGoBack';
import useOrderDetail from '../../hooks/useOrderDetail';
import DataStatus from '../common/DataStatus';
import OrderSummary from './OrderSummary';
import OrderTimeline from './OrderTimeline';

/** Tek siparişin bilgileri ve durum geçmişi; satıcı ve üretici aynı sayfayı kullanır. */
export default function OrderDetailPage() {
  const { t } = useSettings();
  const { id = '' } = useParams<{ id: string }>();
  const { order, state } = useOrderDetail(id);
  const goBack = useGoBack();

  return (
    <div className="order-detail-container">
      <div className="order-detail-breadcrumb">
        <button type="button" onClick={goBack} className="btn-back">
          <ArrowLeft size={16} />
          {t('goBack')}
        </button>
        <span className="order-detail-id-text">
          {t('orderIdLabel')} <strong className="order-detail-id-val">{id}</strong>
        </span>
      </div>

      <DataStatus state={state}>
        {order && (
          <div className="order-detail-grid">
            <OrderSummary order={order} />
            <OrderTimeline order={order} />
          </div>
        )}
      </DataStatus>
    </div>
  );
}
