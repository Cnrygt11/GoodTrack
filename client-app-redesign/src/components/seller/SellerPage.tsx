import { ReactNode, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  AlertTriangle,
  CheckCircle2,
  ClipboardList,
  Clock,
  Package,
  PlusCircle,
  Send,
  XCircle,
} from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { useConnectionsQuery } from '../../hooks/useConnectionsData';
import useSellerOrders from '../../hooks/useSellerOrders';
import type { Product } from '../../types/api';
import type { ListFilter, SellerOrderCardActions } from '../../types/orders';
import { ORDER_STATUS } from '../../utils/constants';
import { combineDataStates } from '../../utils/dataState';
import CatalogPage from '../catalog/CatalogPage';
import DataStatus from '../common/DataStatus';
import OrderList, { OrderTab } from '../orders/OrderList';
import AddFieldModal from './AddFieldModal';
import BrokenDetailsModal from './BrokenDetailsModal';
import DefectReportModal from './DefectReportModal';
import FirstOrderSteps from './FirstOrderSteps';
import OrderForm from './OrderForm';
import SellerOrderCard from './SellerOrderCard';
import styles from './SellerPage.module.css';

const TABS: readonly (OrderTab & { key: ListFilter })[] = [
  { key: ORDER_STATUS.AWAITING, label: 'tabAwaiting', icon: <Clock size={20} /> },
  { key: ORDER_STATUS.BROKEN, label: 'tabBroken', icon: <AlertTriangle size={20} /> },
  { key: ORDER_STATUS.PRODUCTION, label: 'tabProduction', icon: <Clock size={20} /> },
  { key: ORDER_STATUS.COMPLETED, label: 'tabCompleted', icon: <CheckCircle2 size={20} /> },
  { key: ORDER_STATUS.DELIVERED, label: 'tabDeliveredSeller', icon: <CheckCircle2 size={20} /> },
  { key: ORDER_STATUS.DEFECTIVE, label: 'tabReportedIssues', icon: <XCircle size={20} /> },
  { key: ORDER_STATUS.TO_SHIP, label: 'tabToShip', icon: <Send size={20} /> },
];

export default function SellerPage() {
  const { t } = useSettings();
  const navigate = useNavigate();
  const { connections, state: connectionsState } = useConnectionsQuery();
  const { activeTab, listFilter, setTab, list, unseen, form, actions, fields } = useSellerOrders();
  // Üretici ve alanlar gelmeden form eksik görünür; satıcı alanı doldurmadan sipariş gönderebilir.
  const formState = combineDataStates(connectionsState, fields.state);
  const [brokenOrder, setBrokenOrder] = useState<Product | null>(null);

  const openNewOrder = () => {
    // Yarım kalan düzenleme yeni sipariş sanılmasın.
    if (form.isEditing) form.clear();
    setTab('create');
  };

  const cardActions: SellerOrderCardActions = {
    onEdit: form.startEdit,
    onCancel: actions.cancelOrder,
    onRequestCancel: actions.requestCancel,
    onApprove: actions.approveOrder,
    onReportDefect: actions.reportDefect,
    onShip: actions.shipOrder,
    onViewTimeline: (order) => navigate(`/seller/orders/${order.id}`),
    onViewBrokenNote: setBrokenOrder,
  };

  return (
    <div id="seller-screen">
      <div className={styles['seller-tab-nav']}>
        <TabButton
          active={activeTab === 'list'}
          onClick={() => setTab(listFilter)}
          icon={<ClipboardList size={16} />}
          label={t('tabSentOrders')}
        />
        <TabButton
          active={activeTab === 'create'}
          onClick={openNewOrder}
          icon={<PlusCircle size={16} />}
          label={t('tabCreateOrder')}
        />
        <TabButton
          active={activeTab === 'catalog'}
          onClick={() => setTab('catalog')}
          icon={<Package size={16} />}
          label={t('btnMyProducts')}
        />
      </div>

      {activeTab === 'create' && (
        <DataStatus state={formState}>
          <OrderForm
            form={form}
            connections={connections}
            extraFieldDefs={fields.extraFieldDefs}
            onRemoveField={fields.removeField}
            onOpenFieldModal={fields.openModal}
          />
        </DataStatus>
      )}

      {activeTab === 'catalog' && (
        <CatalogPage
          formState={formState}
          extraFieldDefs={fields.extraFieldDefs}
          onOpenFieldModal={fields.openModal}
          onRemoveField={fields.removeField}
        />
      )}

      {activeTab === 'list' && (
        <>
          <h2 className="orders-title">
            {t('sellerDashboardTitlePart1')} {t('sellerDashboardTitlePart2')}
          </h2>
          <OrderList
            tabs={TABS}
            activeTab={listFilter}
            onTabChange={(tab) => setTab(tab as ListFilter)}
            countOf={unseen.countOf}
            list={list}
            emptyHint={<FirstOrderSteps onCreateOrder={openNewOrder} />}
            renderOrder={(order) => (
              <SellerOrderCard
                key={order.id}
                product={order}
                isUnseen={unseen.isFresh(order.id)}
                onMarkSeen={unseen.dismiss}
                isBusy={actions.busyIds.has(order.id)}
                actions={cardActions}
              />
            )}
          />
        </>
      )}

      <AddFieldModal {...fields.modal} />
      <DefectReportModal {...actions.defectModal} />
      <BrokenDetailsModal
        isOpen={brokenOrder !== null}
        onClose={() => setBrokenOrder(null)}
        product={brokenOrder}
      />
    </div>
  );
}

interface TabButtonProps {
  active: boolean;
  onClick: () => void;
  icon: ReactNode;
  label: string;
}

function TabButton({ active, onClick, icon, label }: TabButtonProps) {
  return (
    <button
      aria-pressed={active}
      type="button"
      className={`${styles['seller-tab-btn']}${active ? ' ' + styles['seller-tab-btn--active'] : ''}`}
      onClick={onClick}
    >
      {icon}
      {label}
    </button>
  );
}
