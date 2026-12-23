import { useMemo } from 'react';
import { Loader2, Package, Sparkles } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useCatalog from '../../hooks/useCatalog';
import usePagination from '../../hooks/usePagination';
import type { ExtraFieldDef } from '../../types/api';
import type { DataState } from '../../utils/dataState';
import DataStatus from '../common/DataStatus';
import Pagination from '../ui/Pagination';
import CatalogForm from './CatalogForm';
import CatalogItemCard from './CatalogItemCard';

const PAGE_SIZE = 20;

interface CatalogPageProps {
  /** Ekleme formunun üretici ve alan verisi. */
  formState: DataState;
  extraFieldDefs: ExtraFieldDef[];
  onOpenFieldModal: () => void;
  onRemoveField: (id: string) => Promise<void>;
}

export default function CatalogPage({
  formState,
  extraFieldDefs,
  onOpenFieldModal,
  onRemoveField,
}: CatalogPageProps) {
  const { t } = useSettings();
  const catalog = useCatalog();
  const newestFirst = useMemo(
    () => [...catalog.catalogProducts].reverse(),
    [catalog.catalogProducts],
  );
  const { pageItems, currentPage, totalPages, setCurrentPage } = usePagination(
    newestFirst,
    PAGE_SIZE,
  );

  return (
    <div id="catalog-screen">
      <div className="catalog-header">
        <h2>
          {t('productCatalogTitlePart1')}{' '}
          <span className="seller-accent">{t('productCatalogTitlePart2')}</span>
        </h2>
        <button
          type="button"
          className="btn-primary btn-etsy-sync"
          onClick={catalog.importFromEtsy}
          disabled={catalog.isImporting}
        >
          {catalog.isImporting ? (
            <Loader2 className="animate-spin" size={14} />
          ) : (
            <Sparkles size={14} />
          )}
          {t(catalog.isImporting ? 'etsyImportingListings' : 'etsyImportListings')}
        </button>
      </div>

      <DataStatus state={formState}>
        <CatalogForm
          form={catalog.form}
          connections={catalog.connections}
          extraFieldDefs={extraFieldDefs}
          onOpenFieldModal={onOpenFieldModal}
          onRemoveField={onRemoveField}
        />
      </DataStatus>

      <h2>
        {t('registeredCatalogProductsTitlePart1')}{' '}
        <span className="seller-accent">{t('registeredCatalogProductsTitlePart2')}</span>
      </h2>

      <DataStatus state={catalog.state}>
        {newestFirst.length === 0 ? (
          <div className="empty-state catalog-empty">
            <Package size={36} aria-hidden="true" />
            <p>{t('noCatalogProducts')}</p>
          </div>
        ) : (
          <div className="product-list">
            {pageItems.map((product) => (
              <CatalogItemCard
                key={product.id}
                product={product}
                connections={catalog.connections}
                isBusy={catalog.busyKeys.has(product.id)}
                onAssign={catalog.assignManufacturer}
                onDelete={catalog.removeProduct}
              />
            ))}
          </div>
        )}
      </DataStatus>

      <Pagination currentPage={currentPage} totalPages={totalPages} onPageChange={setCurrentPage} />
    </div>
  );
}
