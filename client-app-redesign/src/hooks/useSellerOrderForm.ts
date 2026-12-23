import { ChangeEvent, FormEvent, useMemo, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { ROUTES } from '../constants/routes';
import { useConfirm } from '../context/ConfirmContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import {
  api,
  ApiError,
  CatalogProduct,
  ExtraFieldDef,
  ExtraFieldValue,
  Product,
} from '../services/apiClient';
import { ORDER_STATUS } from '../utils/constants';
import { extractErrorMessage } from '../utils/errorUtils';
import { compressImage, makeThumbnail } from '../utils/imageHelper';
import { queueOrderRefresh } from '../utils/orderRefresh';
import { useCatalogProducts, useExtraFieldDefs } from './useCatalogData';
import { useConnectionsQuery } from './useConnectionsData';
import { upsertProduct } from './useProductsData';

type ExtraFields = Record<string, ExtraFieldValue>;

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

const toValues = (fields: ExtraFields | undefined) =>
  Object.fromEntries(Object.entries(fields ?? {}).map(([id, field]) => [id, field.value]));

/** Tanımı olmayan alanlar (Etsy varyasyonu, kişiselleştirme, silinmiş alan) siparişteki adıyla korunur. */
function toExtraFields(
  defs: ExtraFieldDef[],
  values: Record<string, string>,
  current: ExtraFields = {},
): ExtraFields {
  const kept = Object.entries(current).map(([id, field]) => [
    id,
    { ...field, value: values[id] ?? field.value },
  ]);
  const defined = defs.map(({ id, name, type }) => [id, { name, type, value: values[id] ?? '' }]);
  return Object.fromEntries([...kept, ...defined]);
}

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

  const [values, setValues] = useState<FormValues>(EMPTY_FORM);
  const [editingOrder, setEditingOrder] = useState<Product | null>(null);
  const [filledFrom, setFilledFrom] = useState<CatalogProduct | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const isRunning = useRef(false);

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

  const notifySaveError = async (err: unknown) => {
    if (!(err instanceof ApiError && err.status === 402)) {
      showToast(extractErrorMessage(err), true);
      return;
    }
    showToast(t('creditWarnToast'), true);
    const goToCredits = await confirm({
      title: t('creditsLowWarning'),
      message: t('insufficientCredits'),
      confirmText: t('goToBilling'),
      isDestructive: false,
    });
    if (goToCredits) navigate(ROUTES.sellerCredits);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (isRunning.current) return;
    const code = values.code.trim();
    if (!code || !values.mfrId) {
      showToast(t(code ? 'selectMfrRequired' : 'productCodeRequired'), true);
      return;
    }

    isRunning.current = true;
    setIsSaving(true);
    try {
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
    } catch (err: unknown) {
      await notifySaveError(err);
    } finally {
      isRunning.current = false;
      setIsSaving(false);
    }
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
    isSaving,
    clear,
    startEdit,
    cancelEdit,
    handleImageChange,
    handleSubmit,
  };
}

export type SellerOrderForm = ReturnType<typeof useSellerOrderForm>;
