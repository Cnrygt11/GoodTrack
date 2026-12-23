import type { TranslationKey } from '../services/translations';
import { MANUFACTURER_CATEGORIES, TURKISH_PROVINCES } from './constants';
import { foldText } from './text';

/** Galerideki görsel. Görselin kendisi çok uzun bir metin olduğundan listede `id` ile izlenir. */
export interface ShowcaseImage {
  id: string;
  src: string;
}

/** @param batch Birlikte eklenen görsellerin ortak adı; kimlikler bundan türetilir. */
export const toShowcaseImages = (sources: string[], batch: string): ShowcaseImage[] =>
  sources.map((src, index) => ({ id: `${batch}-${index}`, src }));

const findSameName = (names: string[], value: string) =>
  names.find((name) => foldText(name) === foldText(value));

/** Eski kayıtlarda küçük harfle duran il adını listedeki yazımına çevirir. */
export const toProvinceName = (city: string) => findSameName(TURKISH_PROVINCES, city) ?? city;

/** Sunucu kategorileri küçük harfle saklar; ekrandaki seçenekler listedeki yazımı kullanır. */
export const toCategoryName = (keyword: string) =>
  findSameName(MANUFACTURER_CATEGORIES, keyword) ?? keyword;

/** Kategorinin seçili dildeki adı; listede olmayan eski bir değer olduğu gibi gösterilir. */
export function categoryLabel(keyword: string, t: (key: TranslationKey) => string): string {
  const name = findSameName(MANUFACTURER_CATEGORIES, keyword);
  return name ? t(`category_${name.replaceAll(' ', '_')}` as TranslationKey) : keyword;
}
