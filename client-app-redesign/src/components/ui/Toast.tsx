import { CheckCircle2, AlertCircle } from 'lucide-react';
import { useToastState } from '../../context/ToastContext';

/**
 * Sağ alt bildirim: uygulamanın cam panel dilinde (surface + blur + vurgu çubuğu).
 * Durum ikonla ve sol vurgu çubuğuyla anlatılır; alttaki ilerleme çizgisi kapanma süresini gösterir.
 */
export default function Toast() {
  const { isVisible, message, isError, durationMs, seq } = useToastState();

  return (
    <div
      className={`toast ${isVisible ? 'show' : ''} ${isError ? 'error' : ''}`}
      id="toast"
      role={isError ? 'alert' : 'status'}
    >
      <span className="toast-icon">
        {isError ? <AlertCircle size={18} /> : <CheckCircle2 size={18} />}
      </span>
      <span className="toast-message">{message}</span>
      {isVisible && (
        <span
          className="toast-progress"
          key={seq}
          style={{ animationDuration: `${durationMs}ms` }}
        />
      )}
    </div>
  );
}
