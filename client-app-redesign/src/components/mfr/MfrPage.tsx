import { CheckCircle2, Clock, Play, XCircle } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useMfrOrders from '../../hooks/useMfrOrders';
import type { MfrTab } from '../../types/orders';
import { ORDER_STATUS } from '../../utils/constants';
import OrderList, { OrderTab } from '../orders/OrderList';
import BrokenReportModal from './BrokenReportModal';
import DefectDetailsModal from './DefectDetailsModal';
import MfrOrderCard from './MfrOrderCard';

const TABS: readonly (OrderTab & { key: MfrTab })[] = [
  { key: ORDER_STATUS.AWAITING, label: 'tabAwaiting', icon: <Clock size={20} /> },
  { key: ORDER_STATUS.CORRECTED, label: 'tabCorrected', icon: <CheckCircle2 size={20} /> },
  { key: ORDER_STATUS.PRODUCTION, label: 'tabProduction', icon: <Play size={20} /> },
  { key: ORDER_STATUS.COMPLETED, label: 'tabCompleted', icon: <CheckCircle2 size={20} /> },
  { key: ORDER_STATUS.DELIVERED, label: 'tabDelivered', icon: <CheckCircle2 size={20} /> },
  { key: ORDER_STATUS.DEFECTIVE, label: 'tabIssuesMfr', icon: <XCircle size={20} /> },
];

export default function MfrPage() {
  const { t } = useSettings();
  const orders = useMfrOrders();
  const { unseen } = orders;

  return (
    <div id="mfr-screen" className="mfr-theme">
      <h2 className="orders-title">
        {t('productionDashboardTitlePart1')} {t('productionDashboardTitlePart2')}
      </h2>

      <OrderList
        tabs={TABS}
        activeTab={orders.activeTab}
        onTabChange={orders.setActiveTab}
        countOf={unseen.countOf}
        list={orders.list}
        emptyHint={<p>{t('mfrFirstOrderHint')}</p>}
        renderOrder={(order) => (
          <MfrOrderCard
            key={order.id}
            product={order}
            isUnseen={unseen.isFresh(order.id)}
            onMarkSeen={unseen.dismiss}
            isBusy={orders.busyIds.has(order.id)}
            onUpdateStatus={orders.updateStatus}
            onReportBroken={orders.openBrokenReport}
            onOpenDefectDetails={orders.openDefectDetails}
            onOpenTimeline={orders.openTimeline}
            onRespondCancel={orders.respondToCancel}
          />
        )}
      />

      <DefectDetailsModal {...orders.defectModal} />
      {orders.brokenModal.isOpen && <BrokenReportModal {...orders.brokenModal} />}
    </div>
  );
}
