import type { EtsyOrderSyncResult } from '../types/api';
import type { TranslationKey } from '../services/translations';

/** Eşitleme sayaçlarını kullanıcı metnine çevirir; aktarılamayan siparişler ayrı uyarı olarak döner. */
export function summarizeOrderSync(
  result: EtsyOrderSyncResult,
  t: (key: TranslationKey) => string,
): { success: string; warning: string | null } {
  const line = (key: TranslationKey, count: number) =>
    count > 0 ? [t(key).replace('{count}', String(count))] : [];

  const done = [
    ...line('etsySyncCreated', result.created),
    ...line('etsySyncCancelled', result.cancelled),
  ];
  const problems = [
    ...line('etsySyncNoCredits', result.skippedInsufficientCredits),
    ...line('etsySyncUnassigned', result.skippedUnassigned),
    ...line('etsySyncFailed', result.failed),
  ];
  return {
    success: done.join(' ') || t('etsySyncNothingNew'),
    warning: problems.join(' ') || null,
  };
}
