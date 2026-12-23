import { useState } from 'react';
import { Image as ImageIcon, Loader2, Search } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useManufacturerDirectory, { type DirectorySort } from '../../hooks/useManufacturerDirectory';
import DataStatus from '../common/DataStatus';
import Lightbox from '../ui/Lightbox';
import DirectoryFilterPanel from './DirectoryFilterPanel';
import ManufacturerCard from './ManufacturerCard';

export default function ManufacturerDirectory() {
  const { t } = useSettings();
  const directory = useManufacturerDirectory();
  const { filters, changeFilters, manufacturers, isLoadingMore } = directory;
  const [zoomedImage, setZoomedImage] = useState<string | null>(null);

  return (
    <div className="smfr-page">
      <div className="smfr-header">
        <h1>{t('b2bDirectoryTitle')}</h1>
        <p>{t('b2bDirectorySubtitle')}</p>
      </div>

      <div className="b2b-grid">
        <DirectoryFilterPanel
          filters={filters}
          onChange={changeFilters}
          onReset={directory.isFiltered ? directory.resetFilters : undefined}
        />

        <div className="smfr-results">
          <div className="smfr-toolbar">
            <div className="smfr-search-box">
              <Search size={15} />
              <input
                type="text"
                value={filters.name}
                onChange={(e) => changeFilters({ name: e.target.value })}
                placeholder={t('searchByNamePlaceholder')}
                aria-label={t('searchByNamePlaceholder')}
              />
            </div>
            <select
              className="smfr-sort-select"
              value={filters.sort}
              onChange={(e) => changeFilters({ sort: e.target.value as DirectorySort })}
              aria-label={t('sortLabel')}
            >
              <option value="completeness">{t('sortCompleteness')}</option>
              <option value="name">{t('sortByName')}</option>
              <option value="city">{t('sortByCity')}</option>
            </select>
          </div>

          <DataStatus state={directory.state}>
            <div className="smfr-results-bar">
              <span>
                {t('manufacturersFound')} <strong>{directory.totalCount}</strong>
              </span>
            </div>
            {manufacturers.length === 0 ? (
              <div className="card smfr-empty-card">
                <ImageIcon size={32} className="smfr-empty-icon" />
                <p>{t('searchNoResults')}</p>
              </div>
            ) : (
              <div className="smfr-card-grid">
                {manufacturers.map((manufacturer) => (
                  <ManufacturerCard
                    key={manufacturer.username}
                    manufacturer={manufacturer}
                    onZoom={setZoomedImage}
                  />
                ))}
              </div>
            )}
            {directory.hasMore && (
              <div className="smfr-loadmore-wrapper">
                <button
                  type="button"
                  className="btn-secondary"
                  onClick={directory.loadMore}
                  disabled={isLoadingMore}
                >
                  {isLoadingMore && <Loader2 className="animate-spin" size={14} />}
                  {t('loadMoreBtn')}
                </button>
              </div>
            )}
          </DataStatus>
        </div>
      </div>

      <Lightbox
        isOpen={zoomedImage !== null}
        src={zoomedImage}
        onClose={() => setZoomedImage(null)}
      />
    </div>
  );
}
