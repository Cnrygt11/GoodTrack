import { useState } from 'react';
import { AlertCircle, CheckCircle2, Loader2, Package, Trash2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { api } from '../../services/apiClient';
import { translateFieldName } from '../../services/translations';
import type { CatalogProduct, ConnectionUser } from '../../types/api';
import Lightbox from '../ui/Lightbox';

const SAVED_NOTICE_MS = 1500;

interface CatalogItemCardProps {
  product: CatalogProduct;
  connections: ConnectionUser[];
  isBusy: boolean;
  onDelete: (product: CatalogProduct) => void;
  onAssign: (product: CatalogProduct, mfrId: string) => Promise<boolean>;
}

export default function CatalogItemCard({
  product,
  connections,
  isBusy,
  onDelete,
  onAssign,
}: CatalogItemCardProps) {
  const { t, language } = useSettings();
  const [isImageOpen, setIsImageOpen] = useState(false);
  // Liste yalnız küçük görseli taşır; tam görsel ilk büyütmede çekilir.
  const [fullImage, setFullImage] = useState<string | null>(null);
  const [chosenMfrId, setChosenMfrId] = useState<string | null>(null);
  const [isJustSaved, setIsJustSaved] = useState(false);

  const thumbnail = product.thumbnailImage ?? product.image;
  // Bağlantısı kaldırılmış üreticiye sipariş gitmez; atanmamış sayılır.
  const assignedMfrId = connections.some((c) => c.id === product.mfrId) ? product.mfrId : '';
  const fields = Object.entries(product.extras ?? {}).filter(([, field]) => field.value);

  const openImage = () => {
    setIsImageOpen(true);
    if (fullImage) return;
    api
      .getCatalogById(product.id)
      .then((full) => setFullImage(full.image))
      .catch(() => {
        // Tam görsel alınamazsa küçük görsel gösterilmeye devam eder.
      });
  };

  const assign = async (mfrId: string) => {
    setChosenMfrId(mfrId);
    const isSaved = await onAssign(product, mfrId);
    setChosenMfrId(null);
    if (!isSaved) return;
    setIsJustSaved(true);
    window.setTimeout(() => setIsJustSaved(false), SAVED_NOTICE_MS);
  };

  return (
    <div className="product-card catalog-card">
      {thumbnail ? (
        <button
          type="button"
          className="product-thumb product-thumb--clickable"
          onClick={openImage}
          title={t('clickToInspectDetails')}
        >
          <img src={thumbnail} alt={product.text || product.productCode} loading="lazy" />
        </button>
      ) : (
        <div className="product-thumb product-thumb--placeholder">
          <Package size={24} aria-hidden="true" />
        </div>
      )}

      <div className="product-info">
        <div className="product-code">{product.productCode}</div>
        {product.text && <p className="catalog-card-title">{product.text}</p>}

        {!assignedMfrId && (
          <div className="mfr-warning-badge">
            <AlertCircle size={14} aria-hidden="true" />
            {t('mfrNotAssigned')}
          </div>
        )}

        <div className="product-fields">
          {fields.map(([id, field]) => {
            const name = translateFieldName(field.name, language);
            return (
              <div className="product-field-chip" key={id} title={`${name}: ${field.value}`}>
                <strong>{name}:</strong> {field.value}
              </div>
            );
          })}
        </div>
      </div>

      <div className="catalog-card-actions">
        <label className="catalog-assign-label" htmlFor={`assign-${product.id}`}>
          {t('assignedManufacturerLabel')}:
        </label>
        <select
          id={`assign-${product.id}`}
          value={chosenMfrId ?? assignedMfrId}
          onChange={(e) => void assign(e.target.value)}
          disabled={isBusy}
          className="catalog-mfr-select"
        >
          <option value="" disabled>
            {t('selectManufacturerPlaceholder')}
          </option>
          {connections.map((manufacturer) => (
            <option key={manufacturer.id} value={manufacturer.id}>
              {manufacturer.username}
            </option>
          ))}
        </select>

        {isBusy && <Loader2 size={16} className="animate-spin catalog-save-status" />}
        {!isBusy && isJustSaved && (
          <CheckCircle2 size={16} className="catalog-save-status catalog-save-status--done" />
        )}

        <button
          type="button"
          className="btn-secondary catalog-delete-btn"
          onClick={() => onDelete(product)}
          disabled={isBusy}
          title={t('deleteBtn')}
          aria-label={`${t('deleteBtn')}: ${product.productCode}`}
        >
          <Trash2 size={14} />
        </button>
      </div>

      <Lightbox
        isOpen={isImageOpen}
        src={fullImage ?? thumbnail}
        onClose={() => setIsImageOpen(false)}
        altText={product.text || product.productCode}
      />
    </div>
  );
}
