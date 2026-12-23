import { ChangeEvent, FormEvent, useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { ROUTES } from '../constants/routes';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api, ApiError, CatalogProduct, Product } from '../services/apiClient';
import { ORDER_STATUS } from '../utils/constants';
import { toExtraFields, toValues } from '../utils/extraFields';
import { compressImage, makeThumbnail } from '../utils/imageHelper';
import { queueOrderRefresh } from '../utils/orderRefresh';
import { useCatalogProducts, useExtraFieldDefs } from './useCatalogData';
import { useConnectionsQuery } from './useConnectionsData';
import { upsertProduct } from './useProductsData';
import useRequest from './useRequest';

const SAVE_KEY = 'save';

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

const EMPTY_FORM: FormValues = {
  code: '',
  text: '',
  mfrId: '',
  image: null,
  thumbnail: null,
  imageLabel: '',
  catalogProductId: null,
  extras: {},
};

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
    update({
      text: product.text ?? '',
      mfrId: connections.some((c) => c.id === product.mfrId) ? product.mfrId : '',
      extras: toValues(product.extras),
      ...(preview && {
        image: preview,
        thumbnail: product.thumbnailImage ?? null,
        imageLabel: t('catalogImageLabel'),
        catalogProductId: product.id,
      }),
    });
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

  const handleImageChange = async (e: ChangeEvent<HTMLInputElement>) => {
    const input = e.target;
    const file = input.files?.[0];
    if (!file) return;
    try {
      const [image, thumbnail] = await Promise.all([compressImage(file), makeThumbnail(file)]);
      update({ image, thumbnail, imageLabel: file.name, catalogProductId: null });
    } catch {
      showToast(t('imageCompressionError'), true);
    } finally {
      input.value = ''; // Aynı dosya yeniden seçilebilsin.
    }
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
      : await api.createProduct({ ...payload, completed: false });
    upsertProduct(queryClient, saved);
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
        if (!(err instanceof ApiError && err.status === 402)) throw err;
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
    isSaving: busyKeys.has(SAVE_KEY),
    clear,
    startEdit,
    cancelEdit,
    handleImageChange,
    handleSubmit,
  };
}

export type SellerOrderForm = ReturnType<typeof useSellerOrderForm>;
