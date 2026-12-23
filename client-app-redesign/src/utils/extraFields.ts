import type { ExtraFieldDef, ExtraFieldValue } from '../types/api';

export type ExtraFields = Record<string, ExtraFieldValue>;

/** Kayıttaki ek alanları form değerlerine çevirir (alan kimliği ve yazılan metin). */
export const toValues = (fields: ExtraFields | undefined): Record<string, string> =>
  Object.fromEntries(Object.entries(fields ?? {}).map(([id, field]) => [id, field.value]));

/**
 * Form değerlerini kayıt biçimine çevirir. Tanımı olmayan alanlar (Etsy varyasyonu, kişiselleştirme,
 * silinmiş alan) kayıttaki adıyla korunur.
 */
export function toExtraFields(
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
