import React from 'react';
import {
  ClipboardList,
  PlusCircle,
  Package,
  Clock,
  AlertTriangle,
  CheckCircle2,
  XCircle,
  Send,
} from 'lucide-react';
import useSellerOrders from '../../hooks/useSellerOrders';
import usePagination from '../../hooks/usePagination';
import Pagination from '../ui/Pagination';
import OrderForm from './OrderForm';
import SellerOrderCard from './SellerOrderCard';
import AddFieldModal from './AddFieldModal';
import DefectReportModal from './DefectReportModal';
import BrokenDetailsModal from './BrokenDetailsModal';
import CatalogPage from '../catalog/CatalogPage';
import { ListFilter, SellerOrderCardActions } from '../../types/orders';
import { ORDER_STATUS } from '../../utils/constants';
import styles from './SellerPage.module.css';

const PAGE_SIZE = 20;

function getTabIcon(tab: ListFilter) {
  const size = 20;
  switch (tab) {
    case ORDER_STATUS.AWAITING:
      return <Clock size={size} />;
    case ORDER_STATUS.BROKEN:
      return <AlertTriangle size={size} />;
    case ORDER_STATUS.PRODUCTION:
      return <Clock size={size} />;
    case ORDER_STATUS.COMPLETED:
      return <CheckCircle2 size={size} />;
    case ORDER_STATUS.DELIVERED:
      return <CheckCircle2 size={size} />;
    case ORDER_STATUS.DEFECTIVE:
      return <XCircle size={size} />;
    case ORDER_STATUS.TO_SHIP:
      return <Send size={size} />;
    default:
      return <Package size={size} />;
  }
}

export default function SellerPage() {
  const {
    t,
    connections,
    extraFieldDefs,
    activeTab,
    setActiveTab,
    listFilter,
    setListFilter,
    sortOrder,
    setSortOrder,
    orderSearch,
    setOrderSearch,
    productCode,
    setProductCode,
    orderText,
    setOrderText,
    mfrId,
    setMfrId,
    orderImage,
    imageFileName,
    autofillSuccess,
    extraValues,
    editingProduct,
    actionLoading,
    isFieldModalOpen,
    setIsFieldModalOpen,
    newFieldName,
    setNewFieldName,
    newFieldType,
    setNewFieldType,
    newFieldOptions,
    setNewFieldOptions,
    isDefectModalOpen,
    setIsDefectModalOpen,
    defectNote,
    setDefectNote,
    defectImage,
    defectImageFileName,
    openTimeline,
    activeDropdownId,
    setActiveDropdownId,
    unseenIds,
    badgeCounts,
    filteredProducts,
    handleImageChange,
    handleClearForm,
    handleEditClick,
    handleExtraValueChange,
    handleSubmit,
    handleAddFieldSubmit,
    handleRemoveField,
    handleDeleteClick,
    handleCancelOrder,
    handleRequestCancel,
    handleVerifyOrder,
    handleShipOrder,
    handleDefectImageChange,
    handleDefectReportSubmit,
    handleMarkSingleAsSeen,
    isBrokenModalOpen,
    selectedBrokenProduct,
    openBrokenDetails,
    closeBrokenDetails,
  } = useSellerOrders();

  // Kart aksiyonları tek pakette geçer (bkz. SellerOrderCardActions).
  const cardActions: SellerOrderCardActions = React.useMemo(
    () => ({
      onEdit: handleEditClick,
      onDelete: handleDeleteClick,
      onCancel: handleCancelOrder,
      onRequestCancel: handleRequestCancel,
      onVerify: handleVerifyOrder,
      onShip: handleShipOrder,
      onViewTimeline: openTimeline,
      onMarkSeen: handleMarkSingleAsSeen,
      onViewBrokenNote: openBrokenDetails,
    }),
    [
      handleEditClick,
      handleDeleteClick,
      handleCancelOrder,
      handleRequestCancel,
      handleVerifyOrder,
      handleShipOrder,
      openTimeline,
      handleMarkSingleAsSeen,
      openBrokenDetails,
    ],
  );

  // Aktif durum sekmesindeki siparişleri 20'şerlik sayfalara böl.
  // Sekme veya sıralama değişince 1. sayfaya döner (resetKey).
  const { pageItems, currentPage, totalPages, setCurrentPage } = usePagination(
    filteredProducts,
    PAGE_SIZE,
    `${listFilter}|${sortOrder}|${orderSearch}`,
  );

  const tabs = [
    { key: ORDER_STATUS.AWAITING, label: t('tabAwaiting') },
    { key: ORDER_STATUS.BROKEN, label: t('tabBroken') },
    { key: ORDER_STATUS.PRODUCTION, label: t('tabProduction') },
    { key: ORDER_STATUS.COMPLETED, label: t('tabCompleted') },
    { key: ORDER_STATUS.DELIVERED, label: t('tabDeliveredSeller') },
    { key: ORDER_STATUS.DEFECTIVE, label: t('tabReportedIssues') },
    { key: ORDER_STATUS.TO_SHIP, label: t('tabToShip') },
    // Arşiv (kargolandı/iptal) ana akıştan çıkarıldı: Hesabım menüsündeki Arşiv sayfasında.
  ];

  return (
    <div id="seller-screen">
      {/* Sub-tab navigation */}
      <div className={styles['seller-tab-nav']}>
        <TabButton
          active={activeTab === 'list'}
          onClick={() => setActiveTab('list')}
          icon={<ClipboardList size={16} />}
          label={t('tabSentOrders')}
        />
        <TabButton
          active={activeTab === 'create'}
          onClick={() => setActiveTab('create')}
          icon={<PlusCircle size={16} />}
          label={t('tabCreateOrder')}
        />
        <TabButton
          active={activeTab === 'catalog'}
          onClick={() => setActiveTab('catalog')}
          icon={<Package size={16} />}
          label={t('btnMyProducts')}
        />
      </div>

      {/* Tab panels */}
      {activeTab === 'create' ? (
        <OrderForm
          t={t}
          editingProduct={editingProduct}
          productCode={productCode}
          setProductCode={setProductCode}
          autofillSuccess={autofillSuccess}
          orderImage={orderImage}
          imageFileName={imageFileName}
          onImageChange={handleImageChange}
          orderText={orderText}
          setOrderText={setOrderText}
          mfrId={mfrId}
          setMfrId={setMfrId}
          connections={connections}
          extraFieldDefs={extraFieldDefs}
          extraValues={extraValues}
          onExtraValueChange={handleExtraValueChange}
          onRemoveField={handleRemoveField}
          onOpenFieldModal={() => setIsFieldModalOpen(true)}
          actionLoading={actionLoading}
          onClearForm={handleClearForm}
          onSetActiveTab={setActiveTab}
          onSubmit={handleSubmit}
        />
      ) : activeTab === 'catalog' ? (
        <CatalogPage
          extraFieldDefs={extraFieldDefs}
          onOpenFieldModal={() => setIsFieldModalOpen(true)}
          onRemoveField={handleRemoveField}
        />
      ) : (
        <>
          {/* Dashboard title */}
          <h2 className="orders-title">
            {t('sellerDashboardTitlePart1')} {t('sellerDashboardTitlePart2')}
          </h2>

          <div className="order-filters">
            {tabs.map((tab) => {
              const isActive = listFilter === tab.key;
              const count = badgeCounts[tab.key] || 0;
              return (
                <button
                  key={tab.key}
                  type="button"
                  aria-pressed={isActive}
                  onClick={() => setListFilter(tab.key)}
                >
                  {getTabIcon(tab.key)}
                  {tab.label}
                  {count > 0 && <span>{count}</span>}
                </button>
              );
            })}
          </div>

          {/* List header */}
          <div className="order-toolbar">
            <h3>
              {t('orderListLabel')} <span>{tabs.find((tab) => tab.key === listFilter)?.label}</span>
            </h3>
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
                id="order-sort"
                value={sortOrder}
                onChange={(e) => setSortOrder(e.target.value as 'desc' | 'asc')}
              >
                <option value="desc">{t('newestFirst')}</option>
                <option value="asc">{t('oldestFirst')}</option>
              </select>
            </div>
          </div>

          {/* Product list */}
          <div className={styles['seller-product-list']}>
            {filteredProducts.length === 0 ? (
              <div className={styles['seller-empty-state']}>
                <Package size={36} />
                <p>{t('noOrdersFoundInTab')}</p>
              </div>
            ) : (
              pageItems.map((p) => (
                <SellerOrderCard
                  key={p.id}
                  product={p}
                  listFilter={listFilter}
                  isUnseen={unseenIds[listFilter]?.includes(p.id) ?? false}
                  isDropdownOpen={activeDropdownId === p.id}
                  onDropdownToggle={setActiveDropdownId}
                  actions={cardActions}
                />
              ))
            )}
          </div>

          <Pagination
            currentPage={currentPage}
            totalPages={totalPages}
            onPageChange={setCurrentPage}
          />
        </>
      )}

      {/* Modals */}
      <AddFieldModal
        isOpen={isFieldModalOpen}
        onClose={() => setIsFieldModalOpen(false)}
        t={t}
        newFieldName={newFieldName}
        setNewFieldName={setNewFieldName}
        newFieldType={newFieldType}
        setNewFieldType={setNewFieldType}
        newFieldOptions={newFieldOptions}
        setNewFieldOptions={setNewFieldOptions}
        actionLoading={actionLoading}
        onSubmit={handleAddFieldSubmit}
      />

      <DefectReportModal
        isOpen={isDefectModalOpen}
        onClose={() => setIsDefectModalOpen(false)}
        t={t}
        defectNote={defectNote}
        setDefectNote={setDefectNote}
        defectImage={defectImage}
        defectImageFileName={defectImageFileName}
        actionLoading={actionLoading}
        onImageChange={handleDefectImageChange}
        onSubmit={handleDefectReportSubmit}
      />

      <BrokenDetailsModal
        isOpen={isBrokenModalOpen}
        onClose={closeBrokenDetails}
        product={selectedBrokenProduct}
      />
    </div>
  );
}

// --- Internal helper components ---

interface TabButtonProps {
  active: boolean;
  onClick: () => void;
  icon: React.ReactNode;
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
