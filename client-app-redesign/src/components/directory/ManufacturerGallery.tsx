import { Image as ImageIcon, Loader2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useManufacturerGallery from '../../hooks/useManufacturerGallery';

interface ManufacturerGalleryProps {
  manufacturerId: string;
  count: number;
  onZoom: (image: string) => void;
}

/** Üreticinin vitrini. Liste yalnız görsel sayısını taşır; görseller istenince çekilir. */
export default function ManufacturerGallery({
  manufacturerId,
  count,
  onZoom,
}: ManufacturerGalleryProps) {
  const { t } = useSettings();
  const { images, isLoading, load } = useManufacturerGallery(manufacturerId);

  if (!images) {
    return (
      <button type="button" className="mfr-gallery-load-btn" onClick={load} disabled={isLoading}>
        {isLoading ? <Loader2 size={13} className="animate-spin" /> : <ImageIcon size={13} />}
        {t('viewGalleryBtn')} ({count})
      </button>
    );
  }

  return (
    <div className="mfr-gallery">
      <span className="mfr-gallery-label">
        <ImageIcon size={11} />
        {t('productGalleryLabel')} ({images.length})
      </span>
      <div className="mfr-gallery-strip">
        {images.map((image, index) => (
          <button
            key={image.id}
            type="button"
            className="mfr-gallery-thumb"
            onClick={() => onZoom(image.src)}
            title={t('zoomImage')}
          >
            <img src={image.src} alt={`${t('productGalleryLabel')} ${index + 1}`} />
          </button>
        ))}
      </div>
    </div>
  );
}
