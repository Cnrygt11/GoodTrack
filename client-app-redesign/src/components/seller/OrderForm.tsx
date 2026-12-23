import { Camera, CheckCircle2, Loader2, Plus, Send } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { SellerOrderForm } from '../../hooks/useSellerOrderForm';
import type { ConnectionUser, ExtraFieldDef } from '../../types/api';
import ExtraFieldInputs from '../common/ExtraFieldInputs';
import NoManufacturerNote from './NoManufacturerNote';
import OrderCreditCost from './OrderCreditCost';

interface OrderFormProps {
  form: SellerOrderForm;
  connections: ConnectionUser[];
  extraFieldDefs: ExtraFieldDef[];
  onRemoveField: (id: string) => Promise<void>;
  onOpenFieldModal: () => void;
}

export default function OrderForm({
  form,
  connections,
  extraFieldDefs,
  onRemoveField,
  onOpenFieldModal,
}: OrderFormProps) {
  const { t } = useSettings();
  const { values, update, isEditing, isBusy } = form;

  return (
    <>
      <h2>{t(isEditing ? 'editOrderHeading' : 'createOrderHeading')}</h2>
      <NoManufacturerNote />

      <div className="form-card">
        <h3>{t('productInfo')}</h3>
        <form onSubmit={form.handleSubmit}>
          <div className="form-grid">
            <div className="form-group">
              <label htmlFor="order-code">{t('productCode')}</label>
              <input
                id="order-code"
                type="text"
                placeholder={t('placeholderProductCode')}
                value={values.code}
                onChange={(e) => update({ code: e.target.value })}
                maxLength={100}
                required
              />
              {form.isAutofilled && (
                <span className="form-feedback-success">✓ {t('autofillMatch')}</span>
              )}
            </div>

            <div className="form-group">
              <label htmlFor="field-image">{t('productImage')}</label>
              <div className="image-upload-area">
                <input
                  type="file"
                  accept="image/*"
                  id="field-image"
                  title={t('clickToUpload')}
                  onChange={(e) => form.changeImage(e.target)}
                />
                {values.image ? (
                  <>
                    <img className="image-preview" src={values.image} alt={t('productImage')} />
                    <span className="filename-preview">{values.imageLabel}</span>
                  </>
                ) : (
                  <>
                    <div className="upload-icon">
                      <Camera size={24} />
                    </div>
                    <div className="upload-text">{t('clickToUpload')}</div>
                  </>
                )}
              </div>
            </div>

            {/* Yeni siparişte özel bilgi ek alanlarla girilir; kayıtlı siparişte metin olabilir. */}
            {isEditing && (
              <div className="form-group">
                <label htmlFor="order-text">{t('customText')}</label>
                <input
                  id="order-text"
                  type="text"
                  placeholder={t('enterTextPlaceholder')}
                  value={values.text}
                  onChange={(e) => update({ text: e.target.value })}
                  maxLength={1000}
                />
              </div>
            )}

            <div className="form-group">
              <label htmlFor="order-mfr">{t('mfrToSend')}</label>
              <select
                id="order-mfr"
                value={values.mfrId}
                onChange={(e) => update({ mfrId: e.target.value })}
                required
              >
                <option value="">{t('selectDefault')}</option>
                {connections.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.username}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <ExtraFieldInputs
            defs={extraFieldDefs}
            values={values.extras}
            onChange={form.setExtra}
            onRemove={onRemoveField}
            orderOnlyFields={form.orderOnlyFields}
          />

          <button
            type="button"
            className="add-field-btn btn-flex-inline"
            onClick={onOpenFieldModal}
          >
            <Plus size={16} />
            {t('addNewFeature')}
          </button>

          {/* Düzenleme kredi harcamaz. */}
          {!isEditing && <OrderCreditCost />}

          <div className="form-actions">
            <button
              type="button"
              className="btn-secondary"
              onClick={isEditing ? form.cancelEdit : form.clear}
              disabled={isBusy}
            >
              {t(isEditing ? 'btnDiscard' : 'clearBtn')}
            </button>
            <button type="submit" className="btn-primary btn-flex-inline" disabled={isBusy}>
              {isBusy ? (
                <Loader2 className="animate-spin" size={16} />
              ) : isEditing ? (
                <CheckCircle2 size={16} />
              ) : (
                <Send size={16} />
              )}
              {t(isEditing ? 'saveChanges' : 'sendToProduction')}
            </button>
          </div>
        </form>
      </div>
    </>
  );
}
