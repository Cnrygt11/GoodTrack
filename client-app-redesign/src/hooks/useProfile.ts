import { FormEvent, useMemo, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '../context/AuthContext';
import { useSettings } from '../context/SettingsContext';
import { useToast } from '../context/ToastContext';
import { api, UserProfile } from '../services/apiClient';
import type { TranslationKey } from '../services/translations';
import { ROLES } from '../utils/constants';
import { toDataState } from '../utils/dataState';
import { compressImage, compressWithThumbnail, takeFiles } from '../utils/imageHelper';
import {
  ShowcaseImage,
  toCategoryName,
  toProvinceName,
  toShowcaseImages,
} from '../utils/profileValues';
import useRequest from './useRequest';

export const profileKeys = {
  me: ['profile', 'me'] as const,
};

export const BIO_LIMIT = 500;
export const MIN_SHOWCASE_IMAGES = 3;
export const MAX_SHOWCASE_IMAGES = 10;
const KEYWORD_LIMIT = 3;
const SAVE_KEY = 'save';
const PICTURE_KEY = 'picture';
const GALLERY_KEY = 'gallery';

export interface ProfileValues {
  firstName: string;
  lastName: string;
  email: string;
  phoneNumber: string;
  profilePicture: string;
  profileThumbnail: string;
  city: string;
  address: string;
  bio: string;
  keywords: string[];
  productImages: ShowcaseImage[];
  isVisibleToSellers: boolean;
}

const toValues = (profile: UserProfile | undefined): ProfileValues => ({
  firstName: profile?.firstName ?? '',
  lastName: profile?.lastName ?? '',
  email: profile?.email ?? '',
  phoneNumber: profile?.phoneNumber ?? '',
  profilePicture: profile?.profilePicture ?? '',
  profileThumbnail: profile?.profileThumbnail ?? '',
  city: toProvinceName(profile?.city ?? ''),
  address: profile?.address ?? '',
  bio: profile?.bio ?? '',
  keywords: (profile?.keywords ?? []).map(toCategoryName),
  productImages: toShowcaseImages(profile?.productImages ?? [], 'saved'),
  isVisibleToSellers: profile?.isVisibleToSellers ?? false,
});

function toPayload(values: ProfileValues, isMfr: boolean): Partial<UserProfile> {
  const { city, address, bio, keywords, productImages, isVisibleToSellers, ...personal } = values;
  if (!isMfr) return personal;
  return {
    ...personal,
    city,
    address,
    bio,
    keywords,
    isVisibleToSellers,
    productImages: productImages.map((image) => image.src),
  };
}

function findProblem(values: ProfileValues, isMfr: boolean): TranslationKey | null {
  if (!values.firstName.trim() || !values.lastName.trim()) return 'nameRequiredError';
  if (!isMfr) return null;
  // Galeri boş bırakılabilir; ama doldurulduysa veya mağaza görünür olacaksa en az üç görsel gerekir.
  const count = values.productImages.length;
  const isGalleryNeeded = count > 0 || values.isVisibleToSellers;
  return isGalleryNeeded && count < MIN_SHOWCASE_IMAGES ? 'imageLimitError' : null;
}

/**
 * Oturum sahibinin profili ve düzenleme formu. Yalnız kaydedilmemiş değişiklikler `draft` içinde
 * durur; geri kalan alanlar sunucudaki değeri gösterir.
 */
export default function useProfile() {
  const { user } = useAuth();
  const { showToast } = useToast();
  const { t } = useSettings();
  const queryClient = useQueryClient();
  const { request, busyKeys } = useRequest();
  const isMfr = user?.role === ROLES.MFR;

  const query = useQuery({ queryKey: profileKeys.me, queryFn: () => api.getProfile() });
  const saved = useMemo(() => toValues(query.data), [query.data]);
  const [draft, setDraft] = useState<Partial<ProfileValues>>({});
  const values: ProfileValues = { ...saved, ...draft };

  const change = (patch: Partial<ProfileValues>) => setDraft((old) => ({ ...old, ...patch }));

  /** Görsel hazırlanırken galeri değişmiş olabilir; bu yüzden son hali üzerinden güncellenir. */
  const changeGallery = (update: (images: ShowcaseImage[]) => ShowcaseImage[]) =>
    setDraft((old) => ({
      ...old,
      productImages: update(old.productImages ?? saved.productImages),
    }));

  const toggleKeyword = (keyword: string) => {
    const { keywords } = values;
    if (keywords.includes(keyword)) {
      change({ keywords: keywords.filter((other) => other !== keyword) });
    } else if (keywords.length < KEYWORD_LIMIT) {
      change({ keywords: [...keywords, keyword] });
    } else {
      showToast(t('keywordLimitError'), true);
    }
  };

  const changePicture = (input: HTMLInputElement) => {
    const [file] = takeFiles(input);
    if (!file) return;
    void request(PICTURE_KEY, async () => {
      const { image, thumbnail } = await compressWithThumbnail(file);
      change({ profilePicture: image, profileThumbnail: thumbnail });
    });
  };

  const addImages = (input: HTMLInputElement) => {
    const files = takeFiles(input);
    const room = MAX_SHOWCASE_IMAGES - values.productImages.length;
    if (files.length > room) showToast(t('imageLimitError'), true);
    void request(GALLERY_KEY, async () => {
      // Görseller sırayla açılır; hepsi birden açılırsa telefonun belleği yetmeyebilir.
      const sources: string[] = [];
      for (const file of files.slice(0, room)) sources.push(await compressImage(file));
      const added = toShowcaseImages(sources, `new-${Date.now()}`);
      changeGallery((images) => [...images, ...added]);
    });
  };

  const replaceImage = (id: string, input: HTMLInputElement) => {
    const [file] = takeFiles(input);
    if (!file) return;
    void request(id, async () => {
      const src = await compressImage(file);
      changeGallery((images) => images.map((image) => (image.id === id ? { id, src } : image)));
    });
  };

  const removeImage = (id: string) =>
    changeGallery((images) => images.filter((image) => image.id !== id));

  const save = async (e: FormEvent) => {
    e.preventDefault();
    const problem = findProblem(values, isMfr);
    if (problem) {
      showToast(t(problem), true);
      return;
    }
    const payload = toPayload(values, isMfr);
    if (!(await request(SAVE_KEY, () => api.updateProfile(payload)))) return;
    showToast(t('saveProfileSuccess'));
    queryClient.setQueryData<UserProfile>(profileKeys.me, (old) => old && { ...old, ...payload });
    setDraft({});
    await queryClient.invalidateQueries({ queryKey: profileKeys.me });
  };

  return {
    isMfr,
    username: query.data?.username ?? '',
    state: toDataState(query),
    values,
    change,
    toggleKeyword,
    changePicture,
    removePicture: () => change({ profilePicture: '', profileThumbnail: '' }),
    addImages,
    replaceImage,
    removeImage,
    isSaving: busyKeys.has(SAVE_KEY),
    /** Görsel hazırlanırken de doğrudur; profil görselsiz kaydedilmesin. */
    isBusy: busyKeys.size > 0,
    save,
  };
}

export type ProfileFormState = ReturnType<typeof useProfile>;
