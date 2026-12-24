const MAX_RETRY_DELAY_MS = 30_000;

/** Her başarısız denemeden sonra iki katına çıkan, 30 saniyeyi geçmeyen bekleme süresi. */
export const retryDelay = (attempt: number) => Math.min(MAX_RETRY_DELAY_MS, 1000 * 2 ** attempt);
