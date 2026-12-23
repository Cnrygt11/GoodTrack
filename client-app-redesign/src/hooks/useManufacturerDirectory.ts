import { useEffect, useState } from 'react';
import { keepPreviousData, useInfiniteQuery } from '@tanstack/react-query';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api } from '../services/apiClient';
import { toDataState } from '../utils/dataState';

const PAGE_SIZE = 9;
/** Yazarken her harfte istek gitmesin diye beklenen süre. */
const SEARCH_DELAY_MS = 300;

export type DirectorySort = 'completeness' | 'name' | 'city';

export interface DirectoryFilters {
  name: string;
  cities: string[];
  categories: string[];
  sort: DirectorySort;
}

const NO_FILTERS: DirectoryFilters = { name: '', cities: [], categories: [], sort: 'completeness' };

/** Üretici rehberi: filtreleme, sıralama ve sayfalama sunucuda yapılır. */
export default function useManufacturerDirectory() {
  const { t } = useSettings();
  const { showToast } = useToast();
  const [filters, setFilters] = useState(NO_FILTERS);
  const [searchedName, setSearchedName] = useState('');
  const { cities, categories, sort } = filters;
  const name = filters.name.trim();

  useEffect(() => {
    const timer = setTimeout(() => setSearchedName(name), SEARCH_DELAY_MS);
    return () => clearTimeout(timer);
  }, [name]);

  const query = useInfiniteQuery({
    queryKey: ['manufacturerDirectory', { cities, categories, sort, name: searchedName }] as const,
    queryFn: ({ pageParam }) =>
      api.searchManufacturers({
        city: cities.join(','),
        keyword: categories.join(','),
        name: searchedName,
        sort,
        page: pageParam,
        limit: PAGE_SIZE,
      }),
    initialPageParam: 1,
    getNextPageParam: (lastPage, pages) => (lastPage.hasMore ? pages.length + 1 : undefined),
    placeholderData: keepPreviousData, // Filtre değişince liste, yenisi gelene kadar durur.
  });

  const loadMore = async () => {
    const { isFetchNextPageError } = await query.fetchNextPage();
    if (isFetchNextPageError) showToast(t('mfrLoadMoreError'), true);
  };

  return {
    filters,
    changeFilters: (patch: Partial<DirectoryFilters>) =>
      setFilters((old) => ({ ...old, ...patch })),
    resetFilters: () => setFilters(NO_FILTERS),
    isFiltered:
      name !== '' || cities.length > 0 || categories.length > 0 || sort !== NO_FILTERS.sort,
    state: toDataState(query),
    manufacturers: query.data?.pages.flatMap((page) => page.items) ?? [],
    totalCount: query.data?.pages[0].totalCount ?? 0,
    hasMore: query.hasNextPage,
    isLoadingMore: query.isFetchingNextPage,
    loadMore,
  };
}
