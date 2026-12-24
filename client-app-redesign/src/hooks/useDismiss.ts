import { RefObject, useEffect, useRef } from 'react';

/** Açık menü ve pencereler; Escape yalnız en son açılanı kapatır. */
const openLayers: (() => void)[] = [];

function handleEscape(e: KeyboardEvent) {
  if (e.key === 'Escape') openLayers.at(-1)?.();
}

/**
 * Açık menü veya pencereyi Escape ile ve (alan verilirse) dışına tıklanınca kapatır. Klavye odağı
 * kapanan alanın içinde kaldıysa açan düğmeye döner.
 */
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
    const opener = document.activeElement;
    const dismiss = () => latest.current();
    openLayers.push(dismiss);
    if (openLayers.length === 1) window.addEventListener('keydown', handleEscape);
    return () => {
      openLayers.splice(openLayers.indexOf(dismiss), 1);
      if (openLayers.length === 0) window.removeEventListener('keydown', handleEscape);
      const isFocusLost = !document.activeElement || document.activeElement === document.body;
      if (isFocusLost && opener instanceof HTMLElement) opener.focus({ preventScroll: true });
    };
  }, [isOpen]);

  useEffect(() => {
    if (!isOpen || !area) return;
    const handlePointer = (e: PointerEvent) => {
      if (!area.current?.contains(e.target as Node)) latest.current();
    };
    document.addEventListener('pointerdown', handlePointer);
    return () => document.removeEventListener('pointerdown', handlePointer);
  }, [isOpen, area]);
}
