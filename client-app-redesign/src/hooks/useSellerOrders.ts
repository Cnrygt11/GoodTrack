import { useCallback } from 'react';
import { useSearchParams } from 'react-router-dom';
import { LIST_FILTER_TABS, ListFilter, SellerTabId } from '../types/orders';
import { ORDER_STATUS } from '../utils/constants';
import useOrderFields from './useOrderFields';
import useOrderList from './useOrderList';
import useSellerOrderActions from './useSellerOrderActions';
import useSellerOrderForm from './useSellerOrderForm';
import useUnseenOrders from './useUnseenOrders';

const isListTab = (tab: string | null): tab is ListFilter =>
  LIST_FILTER_TABS.includes(tab as ListFilter);

/** Satıcı sipariş sayfası: adres çubuğundaki sekme ile liste, form ve işlemleri birleştirir. */
export default function useSellerOrders() {
  const [searchParams, setSearchParams] = useSearchParams();
  const tabParam = searchParams.get('tab');
  const activeTab: SellerTabId =
    tabParam === 'create' || tabParam === 'catalog' ? tabParam : 'list';
  const listFilter: ListFilter = isListTab(tabParam) ? tabParam : ORDER_STATUS.AWAITING;

  const setTab = useCallback(
    (tab: ListFilter | 'create' | 'catalog') =>
      setSearchParams((prev) => {
        prev.set('tab', tab);
        return prev;
      }),
    [setSearchParams],
  );

  const list = useOrderList('seller', listFilter);
  const unseen = useUnseenOrders(
    list.products,
    'seller',
    LIST_FILTER_TABS,
    activeTab === 'list' ? listFilter : null,
  );
  return {
    activeTab,
    listFilter,
    setTab,
    list,
    unseen,
    form: useSellerOrderForm(setTab),
    actions: useSellerOrderActions(),
    fields: useOrderFields(),
  };
}
