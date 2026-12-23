import { Sparkles, X } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import type { DirectoryFilters } from '../../hooks/useManufacturerDirectory';
import { MANUFACTURER_CATEGORIES } from '../../utils/constants';
import { categoryLabel } from '../../utils/profileValues';
import CitySelect from '../ui/CitySelect';

interface DirectoryFilterPanelProps {
  filters: DirectoryFilters;
  onChange: (patch: Partial<DirectoryFilters>) => void;
  /** Etkin filtre yoksa verilmez. */
  onReset?: () => void;
}

const toggle = (list: string[], item: string) =>
  list.includes(item) ? list.filter((other) => other !== item) : [...list, item];

export default function DirectoryFilterPanel({
  filters,
  onChange,
  onReset,
}: DirectoryFilterPanelProps) {
  const { t } = useSettings();
  const { cities, categories } = filters;
  const toggleCity = (city: string) => onChange({ cities: toggle(cities, city) });

  return (
    <div className="smfr-sidebar">
      <div className="card smfr-filters-card">
        <div className="smfr-filters-header">
          <h3 className="smfr-filters-title">
            <Sparkles size={16} />
            {t('filtersHeader')}
          </h3>
          {onReset && (
            <button type="button" className="smfr-reset-btn" onClick={onReset}>
              {t('resetFiltersBtn')}
            </button>
          )}
        </div>

        <div>
          <label className="filter-label" htmlFor="directory-city">
            {t('filterByCity')}
          </label>
          <CitySelect
            id="directory-city"
            value=""
            clearOnSelect
            onSelect={(city) => {
              if (!cities.includes(city)) toggleCity(city);
            }}
            placeholder={t('citySelectPlaceholder')}
            noMatchText={t('noCityMatch')}
          />
          {cities.length > 0 && (
            <div className="city-chips">
              {cities.map((city) => (
                <span key={city} className="city-chip">
                  {city}
                  <button
                    type="button"
                    onClick={() => toggleCity(city)}
                    title={t('clearBtn')}
                    aria-label={`${t('clearBtn')}: ${city}`}
                  >
                    <X size={12} />
                  </button>
                </span>
              ))}
            </div>
          )}
        </div>

        <div role="group" aria-labelledby="directory-categories">
          <span id="directory-categories" className="filter-label">
            {t('filterByCategory')}
          </span>
          <div className="filter-checkbox-list--full">
            {MANUFACTURER_CATEGORIES.map((category) => {
              const isChecked = categories.includes(category);
              return (
                <label
                  key={category}
                  className={`filter-checkbox-item${isChecked ? ' filter-checkbox-item--checked' : ''}`}
                >
                  <input
                    type="checkbox"
                    checked={isChecked}
                    onChange={() => onChange({ categories: toggle(categories, category) })}
                  />
                  <span>{categoryLabel(category, t)}</span>
                </label>
              );
            })}
          </div>
        </div>
      </div>
    </div>
  );
}
