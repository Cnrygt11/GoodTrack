import type { EtsyListingSyncResult, EtsyOrderSyncResult } from '../types/api';
import type { TranslationKey } from '../services/translations';

type Translate = (key: TranslationKey) => string;

/** Kullanıcıya gösterilecek sonuç; ikisi birlikte de dolu olabilir. */
export interface SyncSummary {
  success: string | null;
  problem: string | null;
}

const fill = (text: string, count: number) => text.replace('{count}', String(count));

/** Okunamayan mağaza uyarısı; bütün mağazalar okunduysa null. */
export const failedShopsText = (count: number, t: Translate) =>
  count > 0 ? fill(t('etsySyncFailedShops'), count) : null;

/** Eşitleme sayaçlarını kullanıcı metnine çevirir; aktarılamayan siparişler ayrı uyarı olarak döner. */
export function summarizeOrderSync(result: EtsyOrderSyncResult, t: Translate): SyncSummary {
  const line = (key: TranslationKey, count: number) => (count > 0 ? [fill(t(key), count)] : []);

  const done = [
    ...line('etsySyncCreated', result.created),
    ...line('etsySyncCancelled', result.cancelled),
  ];
  const problems = [
    ...line('etsySyncNoCredits', result.skippedInsufficientCredits),
    ...line('etsySyncUnassigned', result.skippedUnassigned),
    ...line('etsySyncFailed', result.failed),
    ...line('etsySyncFailedShops', result.failedShops),
  ];
  const problem = problems.join(' ') || null;
  // "Yeni sipariş yok" yalnız gerçekten hiçbir şey yoksa söylenir.
  return { success: done.join(' ') || (problem ? null : t('etsySyncNothingNew')), problem };
}

export function summarizeListingSync(result: EtsyListingSyncResult, t: Translate): SyncSummary {
  return {
    success: t('etsyListingsImported'),
    problem: failedShopsText(result.failedShops, t),
  };
}
