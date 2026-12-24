const RELOADED_AT_KEY = 'goodtrack-page-reloaded-at';
/** Yenileme sorunu çözmediyse bu süre içinde tekrar denenmez; sayfa sonsuz döngüye girmez. */
const RELOAD_PAUSE_MS = 30_000;

/** Sayfa dosyası indirilemedi (yeni sürümde adı değişti veya bağlantı koptu). */
export class PageLoadError extends Error {
  constructor(cause: unknown) {
    super('Page file could not be loaded', { cause });
    this.name = 'PageLoadError';
  }
}

function reloadOnce(): boolean {
  const reloadedAt = Number(sessionStorage.getItem(RELOADED_AT_KEY));
  if (!navigator.onLine || Date.now() - reloadedAt < RELOAD_PAUSE_MS) return false;
  sessionStorage.setItem(RELOADED_AT_KEY, String(Date.now()));
  window.location.reload();
  return true;
}

/**
 * Yeni sürüm yayınlanınca açık kalan sekmedeki eski dosya adları geçersizleşir. Sayfa bir kez
 * kendiliğinden yenilenir; olmazsa hata ekranı gösterilir.
 */
export function recoverFromMissingFile(cause: unknown): Promise<never> {
  if (reloadOnce()) return new Promise(() => {});
  return Promise.reject(new PageLoadError(cause));
}
