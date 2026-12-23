import type { UseQueryResult } from '@tanstack/react-query';

/** Sayfaların "yükleniyor", "alınamadı" ve "kayıt yok" durumlarını ayırması için sorgu özeti. */
export interface DataState {
  isLoading: boolean;
  /** Gösterilecek veri yokken alınan hata; eski veri varsa o gösterilmeye devam eder. */
  error: unknown;
  retry: () => void;
}

export function toDataState(
  query: Pick<UseQueryResult, 'data' | 'error' | 'isFetching' | 'refetch'>,
): DataState {
  const isMissing = query.data === undefined;
  return {
    isLoading: isMissing && query.isFetching,
    error: isMissing ? query.error : null,
    retry: () => void query.refetch(),
  };
}

/** Birden çok sorguya dayanan sayfanın durumu: biri eksikse sayfa hazır sayılmaz. */
export function combineDataStates(...states: DataState[]): DataState {
  return {
    isLoading: states.some((state) => state.isLoading),
    error: states.find((state) => state.error)?.error ?? null,
    retry: () => states.filter((state) => state.error).forEach((state) => state.retry()),
  };
}
