import { createContext, ReactNode, useCallback, useContext, useRef, useState } from 'react';
import useDismiss from '../hooks/useDismiss';
import { useSettings } from './SettingsContext';

interface ConfirmOptions {
  title: string;
  message: string;
  confirmText?: string;
  cancelText?: string;
  /** Geri alınamayan işlem kırmızı düğmeyle sorulur; belirtilmezse öyle sayılır. */
  isDestructive?: boolean;
}

type Confirm = (options: ConfirmOptions) => Promise<boolean>;

const ConfirmContext = createContext<Confirm | null>(null);

export function ConfirmProvider({ children }: { children: ReactNode }) {
  const { t } = useSettings();
  const [options, setOptions] = useState<ConfirmOptions | null>(null);
  const resolveAnswer = useRef<((accepted: boolean) => void) | null>(null);

  const confirm = useCallback<Confirm>((next) => {
    setOptions(next);
    return new Promise((resolve) => {
      resolveAnswer.current = resolve;
    });
  }, []);

  const answer = (accepted: boolean) => {
    setOptions(null);
    resolveAnswer.current?.(accepted);
    resolveAnswer.current = null;
  };

  useDismiss(options !== null, () => answer(false));

  return (
    <ConfirmContext.Provider value={confirm}>
      {children}
      {options && (
        <div className="modal-overlay modal-overlay--top">
          <div
            className="modal confirm-modal"
            role="alertdialog"
            aria-modal="true"
            aria-labelledby="confirm-title"
            aria-describedby="confirm-message"
          >
            <h3 id="confirm-title" className="confirm-modal-title">
              {options.title}
            </h3>
            <p id="confirm-message" className="confirm-modal-message">
              {options.message}
            </p>
            <div className="modal-actions">
              <button
                type="button"
                className="btn-secondary confirm-modal-btn"
                onClick={() => answer(false)}
                autoFocus
              >
                {options.cancelText || t('cancelDefaultBtn')}
              </button>
              <button
                type="button"
                className={`confirm-modal-btn ${options.isDestructive === false ? 'btn-primary' : 'btn-danger'}`}
                onClick={() => answer(true)}
              >
                {options.confirmText || t('confirmDefaultBtn')}
              </button>
            </div>
          </div>
        </div>
      )}
    </ConfirmContext.Provider>
  );
}

export function useConfirm() {
  const confirm = useContext(ConfirmContext);
  if (!confirm) throw new Error('useConfirm must be used within ConfirmProvider');
  return confirm;
}
