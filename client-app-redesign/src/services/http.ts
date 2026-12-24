import type { User } from '../types/api';
import {
  getStoredToken,
  isCurrentUser,
  isTokenExpiring,
  notifySessionExpired,
  readSession,
  refreshSession,
} from './session';

let rawBaseUrl = '/api';

if (typeof window !== 'undefined') {
  const hostname = window.location.hostname;
  if (hostname === 'goodtrack-client.onrender.com') {
    rawBaseUrl = import.meta.env.VITE_PRODUCTION_API_URL || 'https://goodtrack.onrender.com/api';
  } else if (hostname === 'localhost' || hostname === '127.0.0.1') {
    rawBaseUrl = import.meta.env.VITE_API_URL || '/api';
  } else {
    rawBaseUrl = '/api';
  }
}

if (rawBaseUrl.startsWith('http')) {
  rawBaseUrl = rawBaseUrl.replace(/\/$/, ''); // Remove trailing slash
  if (!rawBaseUrl.endsWith('/api')) {
    rawBaseUrl += '/api';
  }
}
export const BASE_URL = rawBaseUrl;

/** API dışındaki sunucu yolları (canlı bağlantı, sağlık kontrolü). */
export function getServerUrl(path: string) {
  return BASE_URL.replace(/\/api$/, '') + path;
}

export class ApiError extends Error {
  status: number;
  constructor(message: string, status: number) {
    super(message);
    this.status = status;
    this.name = 'ApiError';
  }
}

interface ApiResponseEnvelope<T> {
  success: boolean;
  data?: T;
  message?: string;
}

function sendRequest(
  endpoint: string,
  options: RequestInit,
  token: string | null,
): Promise<Response> {
  const headers = new Headers(options.headers);

  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  if (!(options.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  return fetch(`${BASE_URL}${endpoint}`, { ...options, headers });
}

/** Yenileme ucu: 400/401 oturumun bittiğini gösterir; diğer hatalar geçicidir ve oturumu kapatmaz. */
async function requestRefresh(token: string, refreshToken: string): Promise<User | null> {
  const response = await sendRequest(
    '/auth/refresh',
    { method: 'POST', body: JSON.stringify({ token, refreshToken }) },
    null,
  );
  if (response.status === 400 || response.status === 401) return null;
  if (!response.ok) throw new ApiError('', response.status);
  const envelope = (await response.json()) as ApiResponseEnvelope<User>;
  return envelope.data ?? null;
}

/** Oturumu kapatır; bu arada çıkış yapılmış veya hesap değişmişse yeni oturuma dokunmaz. */
function expireSession(usedToken: string) {
  if (getStoredToken() === usedToken) notifySessionExpired();
}

/** Canlı bağlantı için geçerli token; süresi dolduysa yenilenir, oturum bittiyse null döner. */
export async function getValidToken(): Promise<string | null> {
  const session = readSession();
  if (!session) return null;
  if (!isTokenExpiring(session.token)) return session.token;
  const renewed = await refreshSession(session, requestRefresh);
  if (!renewed) expireSession(session.token);
  return renewed;
}

/** Oturum gerektirmeyen uçlar: token gönderilmez, 401 yanıtı oturum sonu sayılmaz. */
const ANONYMOUS_ENDPOINTS = new Set([
  '/auth/login',
  '/auth/register',
  '/auth/forgot-password',
  '/auth/reset-password',
]);

/** Hiç sonuçlanmaz: önceki hesabın isteğini bekleyen kod, yeni hesabın ekranında çalışmaya devam etmez. */
const NEVER = new Promise<never>(() => {});

export async function apiCall<T>(endpoint: string, options: RequestInit = {}): Promise<T> {
  const session = ANONYMOUS_ENDPOINTS.has(endpoint) ? null : readSession();
  const isAbandoned = () => session !== null && !isCurrentUser(session.userId);
  try {
    const result = await send<T>(endpoint, options, session);
    return isAbandoned() ? NEVER : result;
  } catch (err: unknown) {
    if (isAbandoned()) return NEVER;
    throw err;
  }
}

async function send<T>(endpoint: string, options: RequestInit, session: User | null): Promise<T> {
  let response = await sendRequest(endpoint, options, session?.token ?? null);

  if (response.status === 401 && session) {
    // 401 isteğin işlenmediği anlamına gelir; yenilenen token ile bir kez güvenle tekrarlanır.
    const renewed = await refreshSession(session, requestRefresh);
    if (renewed) response = await sendRequest(endpoint, options, renewed);
    if (response.status === 401) {
      expireSession(renewed ?? session.token);
      throw new ApiError('', response.status);
    }
  }

  if (response.status === 204) {
    return {} as T;
  }

  const text = await response.text();
  if (!text) {
    if (!response.ok) throw new ApiError('', response.status);
    return {} as T;
  }

  let parsed;
  try {
    parsed = JSON.parse(text);
  } catch {
    throw new ApiError(
      response.ok ? 'Sunucudan geçersiz veri biçimi alındı.' : '',
      response.status,
    );
  }

  if (!response.ok) {
    throw new ApiError(typeof parsed?.message === 'string' ? parsed.message : '', response.status);
  }

  if (parsed && typeof parsed === 'object' && 'success' in parsed) {
    const envelope = parsed as ApiResponseEnvelope<T>;
    if (envelope.success) {
      if (envelope.data === undefined) {
        return parsed as T;
      }
      // Zarfın başarı mesajını data nesnesine iliştir: çağıranlar `data.message` ile
      // sunucu mesajına tekdüze erişir (data'nın kendi message alanı varsa dokunulmaz).
      if (
        envelope.message &&
        envelope.data !== null &&
        typeof envelope.data === 'object' &&
        !Array.isArray(envelope.data) &&
        !('message' in (envelope.data as object))
      ) {
        return { ...(envelope.data as object), message: envelope.message } as T;
      }
      return envelope.data;
    } else {
      throw new ApiError(envelope.message || 'İşlem başarısız oldu.', response.status);
    }
  }

  return parsed as T;
}

/** Sunucudaki oturumu kapatır. Yanıtı beklenmez; yerel oturum her durumda kapanır. */
export async function endServerSession(): Promise<void> {
  const session = readSession();
  if (!session) return;
  const { token, refreshToken } = session;
  await sendRequest(
    '/auth/logout',
    // Access token'ın süresi dolmuş olabilir; sunucu oturumu bu ikiliyle de kapatır.
    { method: 'POST', body: JSON.stringify({ token, refreshToken }), keepalive: true },
    token,
  );
}
