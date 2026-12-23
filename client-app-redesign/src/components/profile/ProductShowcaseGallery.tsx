import { useRef } from 'react';
import { Camera, Image as ImageIcon, Plus, Trash2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { MAX_SHOWCASE_IMAGES, MIN_SHOWCASE_IMAGES } from '../../hooks/useProfile';
import type { ShowcaseImage } from '../../utils/profileValues';

interface ProductShowcaseGalleryProps {
  images: ShowcaseImage[];
  onAdd: (input: HTMLInputElement) => void;
  onReplace: (id: string, input: HTMLInputElement) => void;
  onRemove: (id: string) => void;
}

/** Üreticinin vitrin görselleri: ekleme, değiştirme ve silme. */
export default function ProductShowcaseGallery({
  images,
  onAdd,
  onReplace,
  onRemove,
}: ProductShowcaseGalleryProps) {
  const { t } = useSettings();
  const addInput = useRef<HTMLInputElement>(null);
  const isIncomplete = images.length < MIN_SHOWCASE_IMAGES;

  return (
    <div className="form-group" role="group" aria-labelledby="profile-gallery">
      <div className="field-header">
        <span id="profile-gallery" className="field-label">
          {t('productImagesLabel')}
        </span>
        <span className={`field-counter${isIncomplete ? ' field-counter--missing' : ''}`}>
          {images.length} / {MAX_SHOWCASE_IMAGES}
        </span>
      </div>

      <div className="profile-img-grid">
        {images.map((image, index) => (
          <GalleryItem
            key={image.id}
            src={image.src}
            label={`${t('productGalleryLabel')} ${index + 1}`}
            onReplace={(input) => onReplace(image.id, input)}
            onRemove={() => onRemove(image.id)}
          />
        ))}
        {images.length < MAX_SHOWCASE_IMAGES && (
          <button
            type="button"
            onClick={() => addInput.current?.click()}
            className="profile-add-img-btn"
          >
            <Plus size={20} />
            <span>{t('btnAddImage')}</span>
          </button>
        )}
      </div>
      <input
        type="file"
        ref={addInput}
        onChange={(e) => onAdd(e.target)}
        accept="image/*"
        multiple
        className="hidden-file-input"
      />

      {isIncomplete && (
        <div className="showcase-warning">
          <ImageIcon size={14} />
          {t('mfrVisibilityWarning')}
        </div>
      )}
    </div>
  );
}

interface GalleryItemProps {
  src: string;
  label: string;
  onReplace: (input: HTMLInputElement) => void;
  onRemove: () => void;
}

function GalleryItem({ src, label, onReplace, onRemove }: GalleryItemProps) {
  const { t } = useSettings();
  const fileInput = useRef<HTMLInputElement>(null);

  return (
    <div className="profile-img-item">
      <img src={src} alt={label} />
      <div className="profile-img-overlay">
        <button
          type="button"
          onClick={() => fileInput.current?.click()}
          title={t('btnReplace')}
          aria-label={`${t('btnReplace')}: ${label}`}
        >
          <Camera size={14} />
        </button>
        <button
          type="button"
          onClick={onRemove}
          className="delete"
          title={t('deleteBtn')}
          aria-label={`${t('deleteBtn')}: ${label}`}
        >
          <Trash2 size={14} />
        </button>
      </div>
      <input
        type="file"
        ref={fileInput}
        onChange={(e) => onReplace(e.target)}
        accept="image/*"
        className="hidden-file-input"
      />
    </div>
  );
}
