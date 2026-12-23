import { RefObject, useEffect, useRef } from 'react';

/** Açık menü veya pencereyi Escape ile ve (verilirse) alanın dışına tıklanınca kapatır. */
export default function useDismiss(
  isOpen: boolean,
  onDismiss: () => void,
  area?: RefObject<HTMLElement | null>,
) {
  const latest = useRef(onDismiss);
  useEffect(() => {
    latest.current = onDismiss;
  });

  useEffect(() => {
    if (!isOpen) return;
    const handleKey = (e: KeyboardEvent) => {
      if (e.key !== 'Escape' || e.defaultPrevented) return;
      e.preventDefault(); // Üst üste açık pencerelerden yalnız en üstteki kapansın.
      latest.current();
    };
    const handlePointer = (e: PointerEvent) => {
      if (area?.current && !area.current.contains(e.target as Node)) latest.current();
    };
    window.addEventListener('keydown', handleKey, true);
    document.addEventListener('pointerdown', handlePointer);
    return () => {
      window.removeEventListener('keydown', handleKey, true);
      document.removeEventListener('pointerdown', handlePointer);
    };
  }, [isOpen, area]);
}
