import { useState } from 'react';

/** Sunucuda sayfalanan listenin geçerli sayfası; `listKey` (sekme, arama, sıralama) değişince 1. sayfaya döner. */
export default function useServerPage(listKey: string) {
  const [selected, setSelected] = useState({ listKey, page: 1 });
  const page = selected.listKey === listKey ? selected.page : 1;
  return { page, setPage: (next: number) => setSelected({ listKey, page: next }) };
}

export const pageCount = (totalCount: number, pageSize: number) =>
  Math.max(1, Math.ceil(totalCount / pageSize));
