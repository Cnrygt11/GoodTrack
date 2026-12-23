import { X } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { translateFieldName } from '../../services/translations';
import type { ExtraFieldDef, ExtraFieldValue } from '../../types/api';

interface ExtraFieldInputsProps {
  defs: ExtraFieldDef[];
  values: Record<string, string>;
  onChange: (fieldId: string, value: string) => void;
  onRemove: (fieldId: string) => Promise<void>;
  /** Yalnız bu siparişe ait alanlar (ör. Etsy varyasyonu); tanımı olmadığından silinemez. */
  orderOnlyFields?: [string, ExtraFieldValue][];
}

/** Sipariş ve katalog formlarındaki ek alanlar. */
export default function ExtraFieldInputs({
  defs,
  values,
  onChange,
  onRemove,
  orderOnlyFields = [],
}: ExtraFieldInputsProps) {
  const { language, t } = useSettings();

  return (
    <div className="extra-fields">
      {orderOnlyFields.map(([id, field]) => (
        <div className="extra-field-row" key={id}>
          <label className="field-label" htmlFor={`extra-${id}`}>
            {translateFieldName(field.name, language)}
          </label>
          <div className="field-input">
            <input
              id={`extra-${id}`}
              type="text"
              value={values[id] ?? ''}
              maxLength={500}
              onChange={(e) => onChange(id, e.target.value)}
            />
          </div>
        </div>
      ))}

      {defs.map((def) => (
        <div className="extra-field-row" key={def.id}>
          <label className="field-label" htmlFor={`extra-${def.id}`}>
            {def.name}
          </label>
          <span className="field-type">
            {t(def.type === 'text' ? 'orderFormFieldTypeText' : 'orderFormFieldTypeList')}
          </span>
          <div className="field-input">
            {def.type === 'text' ? (
              <input
                id={`extra-${def.id}`}
                type="text"
                placeholder={t('enterField').replace('{name}', def.name)}
                value={values[def.id] ?? ''}
                onChange={(e) => onChange(def.id, e.target.value)}
                maxLength={500}
              />
            ) : (
              <select
                id={`extra-${def.id}`}
                value={values[def.id] ?? ''}
                onChange={(e) => onChange(def.id, e.target.value)}
              >
                <option value="">{t('selectDefault')}</option>
                {def.options.map((option) => (
                  <option key={option} value={option}>
                    {option}
                  </option>
                ))}
              </select>
            )}
          </div>
          <button
            type="button"
            className="del-btn"
            onClick={() => onRemove(def.id)}
            title={t('removeTitle')}
            aria-label={`${t('removeTitle')}: ${def.name}`}
          >
            <X size={12} />
          </button>
        </div>
      ))}
    </div>
  );
}
