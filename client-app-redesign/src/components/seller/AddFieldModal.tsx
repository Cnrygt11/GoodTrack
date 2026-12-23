import { Loader2, PlusCircle, X } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type useOrderFields from '../../hooks/useOrderFields';
import Modal from '../ui/Modal';

type AddFieldModalProps = ReturnType<typeof useOrderFields>['modal'];

export default function AddFieldModal({
  isOpen,
  onClose,
  name,
  setName,
  type,
  setType,
  options,
  setOptions,
  isSaving,
  onSubmit,
}: AddFieldModalProps) {
  const { t } = useSettings();

  return (
    <Modal isOpen={isOpen} onClose={onClose} isForm>
      <div className="modal-header">
        <h3>{t('newFeatureTitle')}</h3>
        <button type="button" onClick={onClose} className="modal-close-btn" title={t('closeBtn')}>
          <X size={18} />
        </button>
      </div>
      <form onSubmit={onSubmit}>
        <div className="form-group mb-14">
          <label htmlFor="new-field-name">{t('featureName')}</label>
          <input
            id="new-field-name"
            type="text"
            placeholder={t('featureNamePlaceholder')}
            value={name}
            onChange={(e) => setName(e.target.value)}
            maxLength={100}
            required
          />
        </div>
        <div className="form-group mb-14">
          <label htmlFor="new-field-type">{t('fieldType')}</label>
          <select id="new-field-type" value={type} onChange={(e) => setType(e.target.value)}>
            <option value="text">{t('fieldTypeText')}</option>
            <option value="select">{t('fieldTypeDropdown')}</option>
          </select>
        </div>
        {type === 'select' && (
          <div className="form-group mb-20">
            <label htmlFor="new-field-options">{t('optionsListLabel')}</label>
            <input
              id="new-field-options"
              type="text"
              placeholder={t('optionsPlaceholder')}
              value={options}
              onChange={(e) => setOptions(e.target.value)}
              required
            />
          </div>
        )}
        <div className="modal-actions">
          <button type="button" className="btn-secondary" onClick={onClose} disabled={isSaving}>
            {t('btnCancel')}
          </button>
          <button
            type="submit"
            className="btn-primary inline-flex-center-gap-4"
            disabled={isSaving}
          >
            {isSaving ? <Loader2 className="animate-spin" size={16} /> : <PlusCircle size={16} />}
            {t('addBtn')}
          </button>
        </div>
      </form>
    </Modal>
  );
}
