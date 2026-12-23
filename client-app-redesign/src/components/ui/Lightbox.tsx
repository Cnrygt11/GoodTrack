import React, { useEffect } from 'react';
import { createPortal } from 'react-dom';
import { X } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useDismiss from '../../hooks/useDismiss';

interface LightboxProps {
  isOpen: boolean;
  src: string | null;
  onClose: () => void;
  altText?: string;
}

export default function Lightbox({ isOpen, src, onClose, altText }: LightboxProps) {
  const { t } = useSettings();
  useDismiss(isOpen, onClose);

  useEffect(() => {
    if (!isOpen) return;
    document.body.style.overflow = 'hidden';
    return () => {
      document.body.style.overflow = '';
    };
  }, [isOpen]);

  if (!isOpen || !src) return null;

  const handleBackdropClick = (e: React.MouseEvent<HTMLDivElement>) => {
    if (e.target === e.currentTarget) {
      onClose();
    }
  };

  return createPortal(
    <div
      className="lightbox-backdrop"
      role="dialog"
      aria-modal="true"
      aria-label={altText || t('detailedView')}
      onClick={handleBackdropClick}
    >
      {/* Close Button */}
      <button
        type="button"
        className="lightbox-close"
        onClick={onClose}
        title={t('closeBtn')}
        aria-label={t('closeBtn')}
      >
        <X size={20} />
      </button>

      {/* Image Container */}
      <div className="lightbox-figure" onClick={(e) => e.stopPropagation()}>
        <img className="lightbox-image" src={src} alt={altText || t('detailedView')} />
      </div>
    </div>,
    document.body,
  );
}
