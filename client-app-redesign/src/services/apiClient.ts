import { apiCall, endServerSession } from './http';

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

/** Sunucunun uçları. İstek, oturum ve hata düzeni `http.ts` içindedir. */
export const api = {
  // Auth
  login(username: string, password: string): Promise<User> {
    return apiCall<User>('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username, password }),
    });
  },

  logout: endServerSession,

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
