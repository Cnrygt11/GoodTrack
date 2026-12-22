import { Factory, Package, Clock, CheckCircle2, XCircle, Play } from 'lucide-react';
import useMfrOrders, { MfrTab } from '../../hooks/useMfrOrders';
import usePagination from '../../hooks/usePagination';
import Pagination from '../ui/Pagination';
import MfrOrderCard from './MfrOrderCard';
import DefectDetailsModal from './DefectDetailsModal';
import BrokenReportModal from './BrokenReportModal';
import { ORDER_STATUS } from '../../utils/constants';

const PAGE_SIZE = 20;

function getTabIcon(tab: MfrTab) {
  switch (tab) {
    case ORDER_STATUS.AWAITING:
      return <Clock size={20} />;
    case ORDER_STATUS.PRODUCTION:
      return <Play size={20} />;
    case ORDER_STATUS.CORRECTED:
    case ORDER_STATUS.COMPLETED:
    case ORDER_STATUS.DELIVERED:
      return <CheckCircle2 size={20} />;
    case ORDER_STATUS.DEFECTIVE:
      return <XCircle size={20} />;
    default:
      return <Package size={20} />;
  }
}

export default function MfrPage() {
  const {
    t,
    activeTab,
    setActiveTab,
    sortOrder,
    setSortOrder,
    orderSearch,
    setOrderSearch,
    selectedDefectProduct,
    isDetailsModalOpen,
    unseenIds,
    badgeCounts,
    openTimeline,
    handleUpdateStatus,
    handleMarkSingleAsSeen,
    openDefectDetails,
    closeDefectDetails,
    isBrokenModalOpen,
    closeBrokenModal,
    handleBrokenSubmit,
    handleRespondCancel,
    actionLoading,
    filteredProducts,
  } = useMfrOrders();

  // Aktif durum sekmesindeki siparişleri 20'şerlik sayfalara böl.
  // Sekme veya sıralama değişince 1. sayfaya döner (resetKey).
  const { pageItems, currentPage, totalPages, setCurrentPage } = usePagination(
    filteredProducts,
    PAGE_SIZE,
    `${activeTab}|${sortOrder}|${orderSearch}`,
  );

  const tabs = [
    { key: ORDER_STATUS.AWAITING, label: t('tabAwaiting') },
    { key: ORDER_STATUS.CORRECTED, label: t('tabCorrected') },
    { key: ORDER_STATUS.PRODUCTION, label: t('tabProduction') },
    { key: ORDER_STATUS.COMPLETED, label: t('tabCompleted') },
    { key: ORDER_STATUS.DELIVERED, label: t('tabDelivered') },
    { key: ORDER_STATUS.DEFECTIVE, label: t('tabIssuesMfr') },
  ];

  return (
    <div id="mfr-screen" className="mfr-theme">
      <h2 className="orders-title">
        {t('productionDashboardTitlePart1')} {t('productionDashboardTitlePart2')}
      </h2>

      <div className="order-filters">
        {tabs.map((tab) => {
          const isActive = activeTab === tab.key;
          const count = badgeCounts[tab.key] || 0;
          return (
            <button key={tab.key} onClick={() => setActiveTab(tab.key)} aria-pressed={isActive}>
              {getTabIcon(tab.key)}
              {tab.label}
              {count > 0 && <span>{count}</span>}
            </button>
          );
        })}
      </div>

      {/* Orders List Header */}
      <div className="order-toolbar">
        <h3>
          {t('orderListLabel')} <span>{tabs.find((t) => t.key === activeTab)?.label}</span>
        </h3>

        {/* Sort Selector */}
        <div className="order-sort">
          <input
            type="text"
            aria-label={t('orderSearchPlaceholder')}
            value={orderSearch}
            onChange={(e) => setOrderSearch(e.target.value)}
            placeholder={t('orderSearchPlaceholder')}
          />
          <label htmlFor="order-sort">{t('sortByDate')}</label>
          <select
            value={sortOrder}
            onChange={(e) => setSortOrder(e.target.value as 'desc' | 'asc')}
            id="order-sort"
          >
            <option value="desc">{t('newestFirst')}</option>
            <option value="asc">{t('oldestFirst')}</option>
          </select>
        </div>
      </div>

      <div className="product-list">
        {filteredProducts.length === 0 ? (
          <div className="empty-state">
            <div className="empty-icon">
              <Factory size={36} />
            </div>
            <p>{t('noOrdersInTab')}</p>
          </div>
        ) : (
          pageItems.map((p) => (
            <MfrOrderCard
              key={p.id}
              product={p}
              activeTab={activeTab}
              isUnseen={unseenIds[activeTab]?.includes(p.id) ?? false}
              onUpdateStatus={handleUpdateStatus}
              onMarkAsSeen={handleMarkSingleAsSeen}
              onOpenDefectDetails={openDefectDetails}
              onOpenTimeline={openTimeline}
              onRespondCancel={handleRespondCancel}
            />
          ))
        )}
      </div>

      <Pagination currentPage={currentPage} totalPages={totalPages} onPageChange={setCurrentPage} />

      <DefectDetailsModal
        isOpen={isDetailsModalOpen}
        onClose={closeDefectDetails}
        product={selectedDefectProduct}
      />

      <BrokenReportModal
        isOpen={isBrokenModalOpen}
        onClose={closeBrokenModal}
        onSubmit={handleBrokenSubmit}
        actionLoading={actionLoading}
      />
    </div>
  );
}
