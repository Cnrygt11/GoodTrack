import { Building2 } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { BIO_LIMIT, type ProfileValues } from '../../hooks/useProfile';
import { MANUFACTURER_CATEGORIES } from '../../utils/constants';
import { categoryLabel } from '../../utils/profileValues';
import CitySelect from '../ui/CitySelect';

interface MfrBusinessFieldsProps {
  values: ProfileValues;
  onChange: (patch: Partial<ProfileValues>) => void;
  onToggleKeyword: (category: string) => void;
}

export default function MfrBusinessFields({
  values,
  onChange,
  onToggleKeyword,
}: MfrBusinessFieldsProps) {
  const { t } = useSettings();

  return (
    <>
      <div className="profile-mfr-divider">
        <h3>
          <Building2 size={16} />
          {t('mfrBusinessInfo')}
        </h3>
      </div>

      <div className="form-row-responsive">
        <div className="form-group">
          <label htmlFor="profile-city">{t('cityLabel')}</label>
          <CitySelect
            id="profile-city"
            value={values.city}
            onSelect={(city) => onChange({ city })}
            onClear={() => onChange({ city: '' })}
            placeholder={t('citySelectPlaceholder')}
            noMatchText={t('noCityMatch')}
          />
        </div>
        <div className="form-group flex-2">
          <label htmlFor="profile-address">{t('addressLabel')}</label>
          <input
            id="profile-address"
            type="text"
            autoComplete="street-address"
            placeholder={t('addressLabel')}
            value={values.address}
            onChange={(e) => onChange({ address: e.target.value })}
          />
        </div>
      </div>

      <div className="form-group">
        <div className="field-header">
          <label htmlFor="profile-bio">{t('bioLabel')}</label>
          <span className="field-counter">
            {values.bio.length} / {BIO_LIMIT}
          </span>
        </div>
        <textarea
          id="profile-bio"
          placeholder={t('bioPlaceholder')}
          value={values.bio}
          maxLength={BIO_LIMIT}
          onChange={(e) => onChange({ bio: e.target.value })}
          rows={4}
          className="bio-textarea"
        />
      </div>

      <div className="form-group" role="group" aria-labelledby="profile-keywords">
        <span id="profile-keywords" className="field-label">
          {t('keywordsLabel')}
        </span>
        <div className="keywords-grid">
          {MANUFACTURER_CATEGORIES.map((category) => {
            const isSelected = values.keywords.includes(category);
            return (
              <button
                key={category}
                type="button"
                aria-pressed={isSelected}
                onClick={() => onToggleKeyword(category)}
                className={`btn-keyword${isSelected ? ' active' : ''}`}
              >
                {categoryLabel(category, t)}
              </button>
            );
          })}
        </div>
      </div>
    </>
  );
}
