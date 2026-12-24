import { AUTH_EVENTS, AUTH_STORAGE_KEYS } from '../constants/authKeys';
import type { User } from '../types/api';

/** Süresi dolmak üzere olan token, istek yolda iken geçersiz kalmasın diye bu kadar erken yenilenir. */
const EXPIRY_MARGIN_MS = 30_000;
const REFRESH_LOCK = 'goodtrack-session-refresh';

/** Yenileme isteğini atan işlev; geçersiz oturumda null döner, geçici hatada (ağ, 429, 5xx) hata fırlatır. */
type RefreshRequest = (token: string, refreshToken: string) => Promise<User | null>;

export function getStoredToken(): string | null {
  return localStorage.getItem(AUTH_STORAGE_KEYS.token);
}

export function storeSession(session: User) {
  localStorage.setItem(AUTH_STORAGE_KEYS.token, session.token);
  localStorage.setItem(AUTH_STORAGE_KEYS.refreshToken, session.refreshToken);
  localStorage.setItem(AUTH_STORAGE_KEYS.username, session.username);
  localStorage.setItem(AUTH_STORAGE_KEYS.role, session.role);
  localStorage.setItem(AUTH_STORAGE_KEYS.userId, session.userId);
}

export function clearSession() {
  Object.values(AUTH_STORAGE_KEYS).forEach((key) => localStorage.removeItem(key));
}

export function readSession(): User | null {
  const token = localStorage.getItem(AUTH_STORAGE_KEYS.token);
  const refreshToken = localStorage.getItem(AUTH_STORAGE_KEYS.refreshToken);
  const username = localStorage.getItem(AUTH_STORAGE_KEYS.username);
  const role = localStorage.getItem(AUTH_STORAGE_KEYS.role) as User['role'] | null;
  const userId = localStorage.getItem(AUTH_STORAGE_KEYS.userId);
  return token && refreshToken && username && role && userId
    ? { token, refreshToken, username, role, userId }
    : null;
}

export function isTokenExpiring(token: string): boolean {
  try {
    const payload = JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')));
    return typeof payload.exp === 'number' && payload.exp * 1000 - Date.now() < EXPIRY_MARGIN_MS;
  } catch {
    return false; // Okunamayan token'a sunucu karar verir (401).
  }
}

/** İsteği başlatan kullanıcı hâlâ oturumda mı? Çıkış yapılmış veya hesap değişmişse false. */
export function isCurrentUser(userId: string): boolean {
  return localStorage.getItem(AUTH_STORAGE_KEYS.userId) === userId;
}

let pendingRefresh: { userId: string; result: Promise<string | null> } | null = null;

/**
 * Oturumu yeniler ve yeni access token'ı döner; oturum bittiyse veya başka hesaba geçildiyse null.
 * Refresh token tek kullanımlıktır: aynı sekmedeki istekler tek yenilemeyi paylaşır, sekmeler de
 * kilitle sıraya girer ve başka sekmenin yenilediği token'ı kullanır.
 */
export function refreshSession(stale: User, request: RefreshRequest): Promise<string | null> {
  if (pendingRefresh?.userId === stale.userId) return pendingRefresh.result;

  const result = withLock(async () => {
    const current = readSession();
    // Önceki hesabın isteği yeni hesabın token'ı ile tekrarlanmamalı.
    if (current?.userId !== stale.userId) return null;
    if (current.token !== stale.token) return current.token;

    const renewed = await request(current.token, current.refreshToken);
    // İstek sürerken çıkış yapıldıysa oturum geri yazılmaz.
    if (!renewed || getStoredToken() !== stale.token) return null;
    storeSession(renewed);
    return renewed.token;
  }).finally(() => {
    if (pendingRefresh?.result === result) pendingRefresh = null;
  });
  pendingRefresh = { userId: stale.userId, result };
  return result;
}

function withLock<T>(action: () => Promise<T>): Promise<T> {
  return navigator.locks ? navigator.locks.request(REFRESH_LOCK, action) : action();
}

export function notifySessionExpired() {
  window.dispatchEvent(new Event(AUTH_EVENTS.unauthorized));
}
