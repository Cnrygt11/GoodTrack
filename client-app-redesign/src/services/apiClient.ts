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

// Domain tipleri types/api.ts'te tanımlıdır; mevcut import'lar kırılmasın diye
// buradan da yeniden dışa aktarılır (yeni kodda '../types' tercih edilir).
export * from '../types/api';
import type {
  User,
  UserProfile,
  ConnectionUser,
  ConnectionRequest,
  CatalogProduct,
  ExtraFieldDef,
  Product,
  PagedResult,
  UserCredit,
  CreditPayment,
  CreditHistoryPage,
  CreditUsage,
  SubscriptionPlanDetail,
  CreditPackage,
  RegisterPayload,
  AdminUser,
  UserStats,
  OrderCounts,
  OrderPageRequest,
  EtsyListingSyncResult,
  EtsyOlderOrdersPreview,
  PasswordResetLink,
  Feedback,
  CreateProductPayload,
  CreateCatalogProductPayload,
  UpdateCatalogProductPayload,
  CreateFieldPayload,
  FeedbackInput,
  EtsyConnectionInfo,
  EtsyOrderSyncResult,
} from '../types/api';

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

export const api = {
  // Auth
  login(username: string, password: string): Promise<User> {
    return apiCall<User>('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username, password }),
    });
  },

  /** Sunucudaki oturumu kapatır. Yanıtı beklenmez; yerel oturum her durumda kapanır. */
  async logout(): Promise<void> {
    const session = readSession();
    if (!session) return;
    const { token, refreshToken } = session;
    await sendRequest(
      '/auth/logout',
      // Access token'ın süresi dolmuş olabilir; sunucu oturumu bu ikiliyle de kapatır.
      { method: 'POST', body: JSON.stringify({ token, refreshToken }), keepalive: true },
      token,
    );
  },

  forgotPassword(email: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>('/auth/forgot-password', {
      method: 'POST',
      body: JSON.stringify({ email }),
    });
  },

  resetPassword(
    token: string,
    newPassword: string,
    confirmNewPassword: string,
  ): Promise<{ message: string }> {
    return apiCall<{ message: string }>('/auth/reset-password', {
      method: 'POST',
      body: JSON.stringify({ token, newPassword, confirmNewPassword }),
    });
  },

  register(registrationData: RegisterPayload): Promise<{ message: string }> {
    return apiCall<{ message: string }>('/auth/register', {
      method: 'POST',
      body: JSON.stringify(registrationData),
    });
  },

  // Connections
  getConnections(): Promise<ConnectionUser[]> {
    return apiCall<ConnectionUser[]>('/connections');
  },

  sendConnectionRequest(username: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/connections?username=${encodeURIComponent(username)}`, {
      method: 'POST',
    });
  },

  getIncomingRequests(): Promise<ConnectionRequest[]> {
    return apiCall<ConnectionRequest[]>('/connections/requests/incoming');
  },

  getSentRequests(): Promise<ConnectionRequest[]> {
    return apiCall<ConnectionRequest[]>('/connections/requests/sent');
  },

  acceptRequest(requestId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/connections/requests/${requestId}`, {
      method: 'PATCH',
      body: JSON.stringify({ status: 'accepted' }),
    });
  },

  rejectRequest(requestId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/connections/requests/${requestId}`, {
      method: 'PATCH',
      body: JSON.stringify({ status: 'rejected' }),
    });
  },

  deleteSentRequest(requestId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/connections/requests/${requestId}`, {
      method: 'DELETE',
    });
  },

  removeConnection(targetId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/connections/${targetId}`, {
      method: 'DELETE',
    });
  },

  // Products
  /** Etkin siparişlerin bir sekmesinden istenen sayfa. */
  getActiveOrders({ tab, search, sort, page, pageSize }: OrderPageRequest) {
    const query = new URLSearchParams({
      tab,
      sort,
      page: String(page),
      pageSize: String(pageSize),
      ...(search && { search }),
    });
    return apiCall<PagedResult<Product>>(`/products/active?${query}`);
  },

  getOrderCounts(): Promise<OrderCounts> {
    return apiCall<OrderCounts>('/products/active/counts');
  },

  /** Arşivlenmiş (kargolandı/iptal) siparişlerin sunucu tarafı sayfalı listesi. */
  getArchivedProducts(page: number, pageSize: number): Promise<PagedResult<Product>> {
    return apiCall<PagedResult<Product>>(`/products/archived?page=${page}&pageSize=${pageSize}`);
  },

  getProductById(productId: string): Promise<Product> {
    return apiCall<Product>(`/products/${productId}`);
  },

  /** Yanıt: oluşturulan sipariş (+ zarf mesajı apiCall tarafından iliştirilir). */
  createProduct(productData: CreateProductPayload): Promise<Product & { message?: string }> {
    return apiCall<Product & { message?: string }>('/products', {
      method: 'POST',
      body: JSON.stringify(productData),
    });
  },

  updateOrderStatus(
    productId: string,
    status: string,
    defectNote?: string | null,
    defectImage?: string | null,
  ): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/products/${productId}/status`, {
      method: 'PUT',
      body: JSON.stringify({ status, defectNote, defectImage }),
    });
  },

  /** Yanıt: bu istekle okundu olan siparişler. */
  markStatusAsRead(status: string): Promise<{ orderIds: string[] }> {
    return apiCall<{ orderIds: string[] }>('/products/read-status', {
      method: 'POST',
      body: JSON.stringify({ status }),
    });
  },

  /** Yanıt: güncellenen sipariş (+ zarf mesajı apiCall tarafından iliştirilir). */
  updateProduct(productId: string, productData: Product): Promise<Product & { message?: string }> {
    return apiCall<Product & { message?: string }>(`/products/${productId}`, {
      method: 'PUT',
      body: JSON.stringify(productData),
    });
  },

  requestOrderCancellation(productId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/products/${productId}/cancellation-requests`, {
      method: 'POST',
    });
  },

  respondToOrderCancellation(productId: string, approve: boolean): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/products/${productId}/cancellation-requests`, {
      method: 'PATCH',
      body: JSON.stringify({ approve }),
    });
  },

  // Catalog
  getCatalog(): Promise<CatalogProduct[]> {
    return apiCall<CatalogProduct[]>('/catalog');
  },

  /** Tek katalog ürününü TAM görseliyle döner (liste yanıtı image taşımaz). */
  getCatalogById(id: string): Promise<CatalogProduct> {
    return apiCall<CatalogProduct>(`/catalog/${id}`);
  },

  addCatalogProduct(
    catalogData: CreateCatalogProductPayload,
  ): Promise<{ product: CatalogProduct; message: string }> {
    return apiCall<{ product: CatalogProduct; message: string }>('/catalog', {
      method: 'POST',
      body: JSON.stringify(catalogData),
    });
  },

  updateCatalogProduct(
    id: string,
    catalogData: UpdateCatalogProductPayload,
  ): Promise<{ product: CatalogProduct; message: string }> {
    return apiCall<{ product: CatalogProduct; message: string }>(`/catalog/${id}`, {
      method: 'PUT',
      body: JSON.stringify(catalogData),
    });
  },

  deleteCatalogProduct(id: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/catalog/${id}`, {
      method: 'DELETE',
    });
  },

  // Fields
  getFields(): Promise<ExtraFieldDef[]> {
    return apiCall<ExtraFieldDef[]>('/fields');
  },

  createField(fieldData: CreateFieldPayload): Promise<{ field: ExtraFieldDef; message: string }> {
    return apiCall<{ field: ExtraFieldDef; message: string }>('/fields', {
      method: 'POST',
      body: JSON.stringify(fieldData),
    });
  },

  deleteField(id: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/fields/${id}`, {
      method: 'DELETE',
    });
  },

  getProfile(): Promise<UserProfile> {
    return apiCall<UserProfile>('/profile');
  },

  getProfileByUsername(username: string): Promise<UserProfile> {
    return apiCall<UserProfile>(`/profile/${encodeURIComponent(username)}`);
  },

  verifyPassword(password: string): Promise<{ success: boolean; message: string }> {
    return apiCall<{ success: boolean; message: string }>('/auth/verify-password', {
      method: 'POST',
      body: JSON.stringify({ password }),
    });
  },

  changePassword(
    oldPassword: string,
    newPassword: string,
    confirmNewPassword: string,
  ): Promise<User> {
    return apiCall<User>('/auth/change-password', {
      method: 'POST',
      body: JSON.stringify({ oldPassword, newPassword, confirmNewPassword }),
    });
  },

  updateProfile(profileData: Partial<UserProfile>): Promise<{ message: string }> {
    return apiCall<{ message: string }>('/profile', {
      method: 'PUT',
      body: JSON.stringify(profileData),
    });
  },

  deactivateAccount(password: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>('/profile/deactivate', {
      method: 'POST',
      body: JSON.stringify({ password }),
    });
  },

  searchManufacturers(opts: {
    city?: string;
    keyword?: string;
    name?: string;
    sort?: string;
    page?: number;
    limit?: number;
    mustHaveGallery?: boolean;
    mustHaveAvatar?: boolean;
  }): Promise<{ items: UserProfile[]; totalCount: number; hasMore: boolean }> {
    const params = new URLSearchParams();
    if (opts.city) params.append('city', opts.city);
    if (opts.keyword) params.append('keyword', opts.keyword);
    if (opts.name) params.append('name', opts.name);
    if (opts.sort) params.append('sort', opts.sort);
    if (opts.page) params.append('page', opts.page.toString());
    if (opts.limit) params.append('limit', opts.limit.toString());
    if (opts.mustHaveGallery) params.append('mustHaveGallery', 'true');
    if (opts.mustHaveAvatar) params.append('mustHaveAvatar', 'true');
    return apiCall<{ items: UserProfile[]; totalCount: number; hasMore: boolean }>(
      `/manufacturers/search?${params.toString()}`,
    );
  },

  /** Bir üreticinin ürün galerisini talep üzerine çeker (dizin listesinde galeri taşınmaz). */
  getManufacturerGallery(manufacturerId: string): Promise<string[]> {
    return apiCall<string[]>(`/manufacturers/${encodeURIComponent(manufacturerId)}/gallery`);
  },

  submitFeedback(payload: FeedbackInput): Promise<{ message: string }> {
    return apiCall<{ message: string }>('/feedback', {
      method: 'POST',
      body: JSON.stringify(payload),
    });
  },

  getAdminUsers(search: string, page: number, pageSize: number): Promise<PagedResult<AdminUser>> {
    const query = new URLSearchParams({
      page: String(page),
      pageSize: String(pageSize),
      ...(search && { search }),
    });
    return apiCall<PagedResult<AdminUser>>(`/admin/users/page?${query}`);
  },

  getUserStats(): Promise<UserStats> {
    return apiCall<UserStats>('/admin/users/stats');
  },

  deleteUser(userId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/admin/users/${userId}`, {
      method: 'DELETE',
    });
  },

  promoteToAdmin(userId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>(`/admin/users/${encodeURIComponent(userId)}/promote`, {
      method: 'POST',
    });
  },

  createPasswordResetLink(username: string): Promise<PasswordResetLink> {
    return apiCall<PasswordResetLink>('/admin/password-reset-links', {
      method: 'POST',
      body: JSON.stringify({ username }),
    });
  },

  grantCredits(userId: string, amount: number, requestId: string): Promise<number> {
    return apiCall<number>(`/admin/users/${encodeURIComponent(userId)}/credits`, {
      method: 'POST',
      body: JSON.stringify({ amount, requestId }),
    });
  },

  assignPlan(userId: string, plan: string): Promise<void> {
    return apiCall<void>(`/admin/users/${encodeURIComponent(userId)}/plan`, {
      method: 'PUT',
      body: JSON.stringify({ plan }),
    });
  },

  getAdminFeedbacks(): Promise<Feedback[]> {
    return apiCall<Feedback[]>('/admin/feedbacks');
  },

  getCredits(): Promise<UserCredit> {
    return apiCall<UserCredit>('/credits');
  },

  getCreditUsageHistory(page: number): Promise<CreditHistoryPage<CreditUsage>> {
    return apiCall<CreditHistoryPage<CreditUsage>>(`/credits/history?page=${page}`);
  },

  getCreditPaymentHistory(page: number): Promise<CreditHistoryPage<CreditPayment>> {
    return apiCall<CreditHistoryPage<CreditPayment>>(`/credits/payments?page=${page}`);
  },

  getPlans(): Promise<SubscriptionPlanDetail[]> {
    return apiCall<SubscriptionPlanDetail[]>('/credits/plans');
  },

  /** Yanıt: güncel UserCredit kaydı (önceki {credits: UserCredit} tipi yanlıştı — cache'i bozuyordu). */
  upgradePlan(plan: string): Promise<UserCredit & { message?: string }> {
    return apiCall<UserCredit & { message?: string }>('/credits/upgrade', {
      method: 'POST',
      body: JSON.stringify({ plan }),
    });
  },

  /** Planı dönem sonunda iptal eder veya bekleyen iptali geri alır. */
  setPlanCancellation(cancel: boolean): Promise<UserCredit> {
    return apiCall<UserCredit>(cancel ? '/credits/cancel-plan' : '/credits/resume-plan', {
      method: 'POST',
    });
  },

  getCreditPackages(): Promise<CreditPackage[]> {
    return apiCall<CreditPackage[]>('/credits/packages');
  },

  /** Kredi paketi satın alımı; güncel UserCredit kaydını döner. */
  topUpCredits(packageId: string): Promise<UserCredit & { message?: string }> {
    return apiCall<UserCredit & { message?: string }>('/credits/topup', {
      method: 'POST',
      body: JSON.stringify({ packageId }),
    });
  },

  // ── Etsy Entegrasyonu API Çağrıları ────────────────────────────────────────
  // Yeni siparişler sunucuya webhook ile gelir; buradaki eşitleme çağrıları elle tetiklenir.
  connectEtsy(payload: {
    callbackUrl: string;
    frontendUrl: string;
  }): Promise<{ oauthUrl: string }> {
    return apiCall<{ oauthUrl: string }>('/etsyauth/connect', {
      method: 'POST',
      body: JSON.stringify(payload),
    });
  },

  getEtsyConnections(): Promise<EtsyConnectionInfo[]> {
    return apiCall<EtsyConnectionInfo[]>('/etsysync/connections');
  },

  getEtsyWebhookConfig(): Promise<{ platformConfigured: boolean }> {
    return apiCall<{ platformConfigured: boolean }>('/etsysync/webhook-config');
  },

  disconnectEtsyShop(shopId: string): Promise<{ message: string }> {
    return apiCall<{ message: string }>('/etsysync/connection/disconnect', {
      method: 'POST',
      body: JSON.stringify({ etsyShopId: shopId }),
    });
  },

  syncEtsyListings(): Promise<EtsyListingSyncResult> {
    return apiCall<EtsyListingSyncResult>('/etsysync/sync-listings', { method: 'POST' });
  },

  previewOlderEtsyOrders(): Promise<EtsyOlderOrdersPreview> {
    return apiCall<EtsyOlderOrdersPreview>('/etsysync/older-orders');
  },

  importOlderEtsyOrders(): Promise<EtsyOrderSyncResult> {
    return apiCall<EtsyOrderSyncResult>('/etsysync/older-orders', { method: 'POST' });
  },

  /** Kredi yetmediği için aktarılamayan ve hâlâ bekleyen Etsy siparişi sayısı. */
  getOrdersWaitingForCredits(): Promise<number> {
    return apiCall<number>('/etsysync/waiting-orders');
  },

  syncEtsyOrders(): Promise<EtsyOrderSyncResult> {
    return apiCall<EtsyOrderSyncResult>('/etsysync/sync-orders', {
      method: 'POST',
    });
  },
};
