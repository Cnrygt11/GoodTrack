import { FormEvent, useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { ROUTES } from '../constants/routes';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api, CatalogProduct, Product } from '../services/apiClient';
import { ApiError } from '../services/http';
import { ORDER_STATUS } from '../utils/constants';
import { toExtraFields, toValues } from '../utils/extraFields';
import { compressWithThumbnail, takeFiles } from '../utils/imageHelper';
import { queueOrderRefresh } from '../utils/orderRefresh';
import { useCatalogProducts, useExtraFieldDefs } from './useCatalogData';
import { useConnectionsQuery } from './useConnectionsData';
import { refreshOrders } from './useProductsData';
import useRequest from './useRequest';
import useRequestId from './useRequestId';

const SAVE_KEY = 'save';
const IMAGE_KEY = 'image';

interface FormValues {
  code: string;
  text: string;
  mfrId: string;
  image: string | null;
  thumbnail: string | null;
  imageLabel: string;
  /** Görsel katalogdan geldiyse base64 kopya yerine bu referans gönderilir. */
  catalogProductId: string | null;
  extras: Record<string, string>;
}

const NO_IMAGE = { image: null, thumbnail: null, imageLabel: '', catalogProductId: null };

const EMPTY_FORM: FormValues = { code: '', text: '', mfrId: '', ...NO_IMAGE, extras: {} };

const previewOf = (order: Product) => order.image ?? order.thumbnailImage ?? null;

/** Sipariş oluşturma ve düzenleme formu; kod katalogdaki bir ürünle eşleşince alanları doldurur. */
export default function useSellerOrderForm(
  setTab: (tab: 'create' | 'awaiting' | 'broken') => void,
) {
  const queryClient = useQueryClient();
  const { connections } = useConnectionsQuery();
  const { catalogProducts } = useCatalogProducts();
  const { extraFieldDefs } = useExtraFieldDefs();
  const { showToast } = useToast();
  const { t } = useSettings();
  const confirm = useConfirm();
  const navigate = useNavigate();
  const { request, busyKeys } = useRequest();
  const { requestIdFor, finishRequest } = useRequestId();

  const [values, setValues] = useState<FormValues>(EMPTY_FORM);
  const [editingOrder, setEditingOrder] = useState<Product | null>(null);
  const [filledFrom, setFilledFrom] = useState<CatalogProduct | null>(null);

  const update = (patch: Partial<FormValues>) => setValues((prev) => ({ ...prev, ...patch }));

  const match = useMemo(() => {
    const code = values.code.trim().toLowerCase();
    if (!code || editingOrder) return null;
    return catalogProducts.find((p) => p.productCode.trim().toLowerCase() === code) ?? null;
  }, [values.code, editingOrder, catalogProducts]);

  // Doldurma yalnız eşleşen ürün değişince yapılır; katalog yenilenince yazılanların üstüne yazılmaz.
  if (match?.id !== filledFrom?.id) {
    setFilledFrom(match);
    if (match) fillFromCatalog(match);
    else if (filledFrom) clearCatalogValues(filledFrom);
  }

  function fillFromCatalog(product: CatalogProduct) {
    const preview = product.thumbnailImage ?? product.image;
    setValues((prev) => ({
      ...prev,
      // Önceki katalog ürününün görseli yeni ürüne taşınmaz; kullanıcının kendi yüklediği görsel kalır.
      ...(prev.catalogProductId !== null && NO_IMAGE),
      text: product.text ?? '',
      mfrId: connections.some((c) => c.id === product.mfrId) ? product.mfrId : '',
      extras: toValues(product.extras),
      ...(preview && {
        image: preview,
        thumbnail: product.thumbnailImage ?? null,
        imageLabel: t('catalogImageLabel'),
        catalogProductId: product.id,
      }),
    }));
  }

  function clearCatalogValues(product: CatalogProduct) {
    setValues((prev) => ({
      ...EMPTY_FORM,
      code: prev.code,
      mfrId: prev.mfrId === product.mfrId ? '' : prev.mfrId,
      // Kullanıcının kendi yüklediği görsel kalır.
      ...(prev.catalogProductId === null && {
        image: prev.image,
        thumbnail: prev.thumbnail,
        imageLabel: prev.imageLabel,
      }),
    }));
  }

  const clear = () => {
    setValues(EMPTY_FORM);
    setEditingOrder(null);
    setFilledFrom(null);
    finishRequest();
  };

  const startEdit = (order: Product) => {
    const preview = previewOf(order);
    setEditingOrder(order);
    setFilledFrom(null);
    setValues({
      code: order.code,
      text: order.text ?? '',
      mfrId: order.mfrId,
      image: preview,
      thumbnail: order.thumbnailImage ?? null,
      imageLabel: preview ? t('currentImageLabel') : '',
      catalogProductId: order.catalogProductId ?? null,
      extras: toValues(order.extras),
    });
    setTab('create');
  };

  const cancelEdit = () => {
    setTab(editingOrder?.status === ORDER_STATUS.BROKEN ? 'broken' : 'awaiting');
    clear();
  };

  /** Liste yalnız küçük görseli taşır; görsel değişmediyse siparişin tam görseli aynen geri gönderilir. */
  const resolveImage = async () => {
    if (values.catalogProductId || values.image === null) return null;
    if (!editingOrder || values.image !== previewOf(editingOrder)) return values.image;
    return (await api.getProductById(editingOrder.id)).image;
  };

  const changeImage = (input: HTMLInputElement) => {
    const [file] = takeFiles(input);
    if (!file) return;
    void request(IMAGE_KEY, async () => {
      const prepared = await compressWithThumbnail(file);
      update({ ...prepared, imageLabel: file.name, catalogProductId: null });
    });
  };

  const offerCredits = async () => {
    const goToCredits = await confirm({
      title: t('creditsLowWarning'),
      message: t('insufficientCredits'),
      confirmText: t('goToBilling'),
      isDestructive: false,
    });
    if (goToCredits) navigate(ROUTES.sellerCredits);
  };

  const save = async (code: string) => {
    const payload = {
      code,
      image: await resolveImage(),
      thumbnailImage: values.thumbnail,
      catalogProductId: values.catalogProductId,
      text: values.text,
      extras: toExtraFields(extraFieldDefs, values.extras, editingOrder?.extras),
      mfrId: values.mfrId,
      mfrName: connections.find((c) => c.id === values.mfrId)?.username ?? t('mfr'),
    };
    const saved = editingOrder
      ? await api.updateProduct(editingOrder.id, { ...editingOrder, ...payload })
      : await api.createProduct({
          ...payload,
          completed: false,
          requestId: requestIdFor(JSON.stringify(payload)),
        });
    void refreshOrders(queryClient);
    queueOrderRefresh(queryClient, saved.id);
    showToast(t(editingOrder ? 'orderUpdatedSuccess' : 'orderSentSuccess'));
    clear();
    setTab('awaiting');
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    const code = values.code.trim();
    if (!code || !values.mfrId) {
      showToast(t(code ? 'selectMfrRequired' : 'productCodeRequired'), true);
      return;
    }

    let isOutOfCredits = false;
    await request(SAVE_KEY, async () => {
      try {
        await save(code);
      } catch (err: unknown) {
        const status = err instanceof ApiError ? err.status : 0;
        // Sipariş başka yerde değişmiş: yeniden açıldığında güncel hâli gelsin.
        if (status === 409 && editingOrder) queueOrderRefresh(queryClient, editingOrder.id);
        if (status !== 402) throw err;
        isOutOfCredits = true;
      }
    });
    if (isOutOfCredits) await offerCredits();
  };

  return {
    values,
    update,
    setExtra: (fieldId: string, value: string) =>
      setValues((prev) => ({ ...prev, extras: { ...prev.extras, [fieldId]: value } })),
    isEditing: editingOrder !== null,
    /** Siparişte olup satıcının alan tanımlarında bulunmayan bilgiler. */
    orderOnlyFields: Object.entries(editingOrder?.extras ?? {}).filter(
      ([id]) => !extraFieldDefs.some((def) => def.id === id),
    ),
    isAutofilled: match !== null,
    /** Görsel hazırlanırken de doğrudur; sipariş görselsiz gönderilmesin. */
    isBusy: busyKeys.size > 0,
    clear,
    startEdit,
    cancelEdit,
    changeImage,
    handleSubmit,
  };
}

export type SellerOrderForm = ReturnType<typeof useSellerOrderForm>;
