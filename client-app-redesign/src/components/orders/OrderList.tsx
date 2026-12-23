import type { ReactNode } from 'react';
import { Package } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type useOrderList from '../../hooks/useOrderList';
import usePagination from '../../hooks/usePagination';
import type { TranslationKey } from '../../services/translations';
import type { Product } from '../../types/api';
import DataStatus from '../common/DataStatus';
import Pagination from '../ui/Pagination';

const PAGE_SIZE = 20;

export interface OrderTab {
  key: string;
  label: TranslationKey;
  icon: ReactNode;
}

interface OrderListProps {
  tabs: readonly OrderTab[];
  activeTab: string;
  onTabChange: (tab: string) => void;
  countOf: (tab: string) => number;
  list: ReturnType<typeof useOrderList>;
  renderOrder: (order: Product) => ReactNode;
  /** Hiç sipariş yokken gösterilen ilk adım. */
  emptyHint?: ReactNode;
}

/** Satıcı ve üretici sipariş sayfalarının ortak listesi: durum sekmeleri, arama, sıralama, sayfalama. */
export default function OrderList({
  tabs,
  activeTab,
  onTabChange,
  countOf,
  list,
  renderOrder,
  emptyHint,
}: OrderListProps) {
  const { t } = useSettings();
  const { products, orders, state, search, setSearch, sortOrder, setSortOrder } = list;
  const { pageItems, currentPage, totalPages, setCurrentPage } = usePagination(
    orders,
    PAGE_SIZE,
    `${activeTab}|${sortOrder}|${search}`,
  );
  const activeLabel = tabs.find((tab) => tab.key === activeTab)?.label;

  return (
    <>
      <div className="order-filters">
        {tabs.map((tab) => {
          const count = countOf(tab.key);
          return (
            <button
              key={tab.key}
              type="button"
              aria-pressed={activeTab === tab.key}
              onClick={() => onTabChange(tab.key)}
            >
              {tab.icon}
              {t(tab.label)}
              {count > 0 && <span>{count}</span>}
            </button>
          );
        })}
      </div>

      <div className="order-toolbar">
        <h3>
          {t('orderListLabel')} <span>{activeLabel && t(activeLabel)}</span>
        </h3>
        <div className="order-sort">
          <input
            type="search"
            aria-label={t('orderSearchPlaceholder')}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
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

      <DataStatus state={state}>
        {orders.length > 0 ? (
          <div className="product-list">{pageItems.map(renderOrder)}</div>
        ) : (
          <div className="empty-state">
            <div className="empty-icon">
              <Package size={36} aria-hidden="true" />
            </div>
            <p>{t(search.trim() ? 'noOrdersFoundInTab' : 'noOrdersInTab')}</p>
            {products.length === 0 && emptyHint}
          </div>
        )}
      </DataStatus>

      <Pagination currentPage={currentPage} totalPages={totalPages} onPageChange={setCurrentPage} />
    </>
  );
}
