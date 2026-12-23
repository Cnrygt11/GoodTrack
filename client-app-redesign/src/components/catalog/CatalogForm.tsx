import { Loader2, Plus } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { CatalogFormState } from '../../hooks/useCatalog';
import type { ConnectionUser, ExtraFieldDef } from '../../types/api';
import ExtraFieldInputs from '../common/ExtraFieldInputs';
import NoManufacturerNote from '../seller/NoManufacturerNote';

interface CatalogFormProps {
  form: CatalogFormState;
  connections: ConnectionUser[];
  extraFieldDefs: ExtraFieldDef[];
  onOpenFieldModal: () => void;
  onRemoveField: (id: string) => Promise<void>;
}

/** Etsy'den gelmeyen ürünü elle ekleme formu. */
export default function CatalogForm({
  form,
  connections,
  extraFieldDefs,
  onOpenFieldModal,
  onRemoveField,
}: CatalogFormProps) {
  const { t } = useSettings();
  const { values, isSaving } = form;

  return (
    <div className="form-card">
      <h3>{t('addNewCatalogProduct')}</h3>
      <NoManufacturerNote />
      <form onSubmit={form.handleSubmit}>
        <div className="form-grid">
          <div className="form-group">
            <label htmlFor="catalog-code">{t('productCode')}</label>
            <input
              id="catalog-code"
              type="text"
              placeholder={t('placeholderProductCode')}
              value={values.productCode}
              onChange={(e) => form.update({ productCode: e.target.value })}
              maxLength={100}
              required
            />
          </div>

          <div className="form-group">
            <label htmlFor="catalog-mfr">{t('assignedManufacturerLabel')}</label>
            <select
              id="catalog-mfr"
              value={values.mfrId}
              onChange={(e) => form.update({ mfrId: e.target.value })}
              required
            >
              <option value="">{t('selectDefault')}</option>
              {connections.map((manufacturer) => (
                <option key={manufacturer.id} value={manufacturer.id}>
                  {manufacturer.username}
                </option>
              ))}
            </select>
          </div>
        </div>

        <div className="form-section-divider">
          <div className="form-section-header">
            <span className="form-section-title">{t('orderCustomFields')}</span>
            <button
              type="button"
              className="add-field-btn add-field-btn-sm"
              onClick={onOpenFieldModal}
            >
              <Plus size={14} />
              {t('addNewFeature')}
            </button>
          </div>
          {extraFieldDefs.length === 0 ? (
            <p className="form-section-empty">{t('noCustomFieldsDefined')}</p>
          ) : (
            <ExtraFieldInputs
              defs={extraFieldDefs}
              values={values.extras}
              onChange={form.setExtra}
              onRemove={onRemoveField}
            />
          )}
        </div>

        <div className="form-actions">
          <button type="button" className="btn-secondary" onClick={form.clear} disabled={isSaving}>
            {t('clearBtn')}
          </button>
          <button type="submit" className="btn-primary btn-flex-inline" disabled={isSaving}>
            {isSaving ? <Loader2 className="animate-spin" size={16} /> : <Plus size={16} />}
            {t('addToCatalog')}
          </button>
        </div>
      </form>
    </div>
  );
}
