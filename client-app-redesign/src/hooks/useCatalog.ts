import { FormEvent, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api, CatalogProduct } from '../services/apiClient';
import { combineDataStates } from '../utils/dataState';
import { summarizeListingSync } from '../utils/etsySyncSummary';
import { toExtraFields } from '../utils/extraFields';
import { catalogKeys, useCatalogProducts, useExtraFieldDefs } from './useCatalogData';
import { useConnectionsQuery } from './useConnectionsData';
import useRequest from './useRequest';

const CREATE_KEY = 'create';
const IMPORT_KEY = 'import';

interface CatalogFormValues {
  productCode: string;
  mfrId: string;
  extras: Record<string, string>;
}

const EMPTY_FORM: CatalogFormValues = { productCode: '', mfrId: '', extras: {} };

/** Ürün kataloğu: ürün ekleme ve silme, üretici atama, Etsy ürünlerini çekme. */
export default function useCatalog() {
  const queryClient = useQueryClient();
  const { connections, state: connectionsState } = useConnectionsQuery();
  const { catalogProducts, state: catalogState } = useCatalogProducts();
  const { extraFieldDefs } = useExtraFieldDefs();
  const { showToast } = useToast();
  const { t } = useSettings();
  const confirm = useConfirm();
  const { request, busyKeys } = useRequest();
  const [values, setValues] = useState(EMPTY_FORM);

  /** İşlemi yapar ve kataloğu tazeler; ürün, liste yenilenene kadar beklemede kalır. */
  const change = (key: string, job: () => Promise<unknown>) =>
    request(key, async () => {
      await job();
      await queryClient.invalidateQueries({ queryKey: catalogKeys.catalog });
    });

  const nameOf = (mfrId: string) => connections.find((c) => c.id === mfrId)?.username;

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    const productCode = values.productCode.trim();
    const mfrName = nameOf(values.mfrId);
    if (!productCode || !mfrName) {
      showToast(t(productCode ? 'catalogSelectMfrRequired' : 'productCodeRequired'), true);
      return;
    }
    const isAdded = await change(CREATE_KEY, () =>
      api.addCatalogProduct({
        productCode,
        mfrId: values.mfrId,
        mfrName,
        image: null,
        extras: toExtraFields(extraFieldDefs, values.extras),
      }),
    );
    if (!isAdded) return;
    setValues(EMPTY_FORM);
    showToast(t('catalogAddSuccess'));
  };

  const importFromEtsy = async () => {
    let problem: string | null = null;
    const isImported = await change(IMPORT_KEY, async () => {
      problem = summarizeListingSync(await api.syncEtsyListings(), t).problem;
    });
    if (isImported) showToast(problem ?? t('etsyListingsImported'), problem !== null);
  };

  const removeProduct = async (product: CatalogProduct) => {
    const note = product.extras?.etsy_listing_id ? ` ${t('catalogDeleteEtsyNote')}` : '';
    const accepted = await confirm({
      title: t('catalogDeleteTitle'),
      message: t('catalogDeleteMsgFull') + note,
      confirmText: t('catalogDeleteConfirmBtn'),
      isDestructive: true,
    });
    if (!accepted) return;
    if (await change(product.id, () => api.deleteCatalogProduct(product.id))) {
      showToast(t('catalogDeleteSuccess'));
    }
  };

  /** Atamanın kaydedilip kaydedilmediğini döner. */
  const assignManufacturer = (product: CatalogProduct, mfrId: string) => {
    const { productCode, text, length, extras } = product;
    return change(product.id, () =>
      // Kayıt bütün olarak yazılır: gönderilmeyen alan silinir. Yalnız görselde null "değişmedi" demektir.
      api.updateCatalogProduct(product.id, {
        productCode,
        text,
        length,
        extras,
        image: null,
        mfrId,
        mfrName: nameOf(mfrId) ?? '',
      }),
    );
  };

  return {
    state: combineDataStates(connectionsState, catalogState),
    connections,
    catalogProducts,
    busyKeys,
    isImporting: busyKeys.has(IMPORT_KEY),
    importFromEtsy,
    removeProduct,
    assignManufacturer,
    form: {
      values,
      update: (patch: Partial<CatalogFormValues>) => setValues((prev) => ({ ...prev, ...patch })),
      setExtra: (fieldId: string, value: string) =>
        setValues((prev) => ({ ...prev, extras: { ...prev.extras, [fieldId]: value } })),
      clear: () => setValues(EMPTY_FORM),
      isSaving: busyKeys.has(CREATE_KEY),
      handleSubmit,
    },
  };
}

export type CatalogFormState = ReturnType<typeof useCatalog>['form'];
