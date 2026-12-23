import React from 'react';
import useDismiss from '../../hooks/useDismiss';

interface ModalProps {
  isOpen: boolean;
  onClose: () => void;
  children: React.ReactNode;
  style?: React.CSSProperties;
  /** Yazı yazılan pencere yanlışlıkla dışına dokununca kapanmaz; yazılanlar kaybolmasın. */
  isForm?: boolean;
}

export default function Modal({ isOpen, onClose, children, style, isForm = false }: ModalProps) {
  useDismiss(isOpen, onClose);

  if (!isOpen) return null;

  const handleBackdropClick = (e: React.MouseEvent<HTMLDivElement>) => {
    if (!isForm && e.target === e.currentTarget) onClose();
  };

  return (
    <div className="modal-overlay open" onClick={handleBackdropClick}>
      <div className="modal" role="dialog" aria-modal="true" style={style}>
        {children}
      </div>
    </div>
  );
}
