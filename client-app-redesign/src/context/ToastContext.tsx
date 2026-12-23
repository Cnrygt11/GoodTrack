import React, { createContext, useCallback, useContext, useRef, useState } from 'react';

const SUCCESS_DURATION_MS = 2500;
/** Hata metinleri daha uzundur ve kullanıcıdan bir şey ister. */
const ERROR_DURATION_MS = 5000;

interface ToastState {
  isVisible: boolean;
  message: string;
  isError: boolean;
  durationMs: number;
  /** Her gösterimde artar: aynı mesaj arka arkaya gelse de ilerleme çizgisi baştan başlar. */
  seq: number;
}

type ShowToast = (message: string, isError?: boolean) => void;

// İki ayrı context: bildirim açılıp kapanınca yalnız Toast yeniden çizilir, sayfalar çizilmez.
const ToastStateContext = createContext<ToastState | null>(null);
const ShowToastContext = createContext<ShowToast | null>(null);

export function ToastProvider({ children }: { children: React.ReactNode }) {
  const [toast, setToast] = useState<ToastState>({
    isVisible: false,
    message: '',
    isError: false,
    durationMs: SUCCESS_DURATION_MS,
    seq: 0,
  });
  const hideTimer = useRef<number | undefined>(undefined);

  const showToast = useCallback<ShowToast>((message, isError = false) => {
    if (!message) return;
    const durationMs = isError ? ERROR_DURATION_MS : SUCCESS_DURATION_MS;
    setToast((prev) => ({ isVisible: true, message, isError, durationMs, seq: prev.seq + 1 }));
    window.clearTimeout(hideTimer.current); // Önceki bildirimin süresi yenisini erken kapatmasın.
    hideTimer.current = window.setTimeout(
      () => setToast((prev) => ({ ...prev, isVisible: false })),
      durationMs,
    );
  }, []);

  return (
    <ShowToastContext.Provider value={showToast}>
      <ToastStateContext.Provider value={toast}>{children}</ToastStateContext.Provider>
    </ShowToastContext.Provider>
  );
}

export function useToast() {
  const showToast = useContext(ShowToastContext);
  if (!showToast) throw new Error('useToast must be used within ToastProvider');
  return { showToast };
}

export function useToastState() {
  const toast = useContext(ToastStateContext);
  if (!toast) throw new Error('useToastState must be used within ToastProvider');
  return toast;
}
