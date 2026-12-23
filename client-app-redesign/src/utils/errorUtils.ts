import { translations, type Language } from '../services/translations';

// The API returns Turkish messages without stable error codes. Keep this mapping at the display boundary.
const english: Record<string, string> = {
  'Yalnızca satıcılara kredi eklenebilir.': 'Only sellers can receive credits.',
  'Kredi miktarı pozitif bir tam sayı olmalıdır.': translations.en.grantInvalid,
  'Bu miktar kredi bakiyesi sınırını aşıyor.': translations.en.grantLimit,
  'Durum bilgisi zorunludur.': 'Choose a status.',
  "Durum sadece 'accepted' veya 'rejected' olabilir.": 'Accept or reject the request.',
  'Geri bildirim başlığı zorunludur.': 'Enter a feedback subject.',
  'Geri bildirim mesajı zorunludur.': 'Enter a feedback message.',
  'Ürün kodu zorunludur.': 'Enter a product code.',
  'Üretici ID zorunludur.': 'Choose a manufacturer.',
  'Üretici adı zorunludur.': 'Enter the manufacturer name.',
  'Özellik adı zorunludur.': 'Enter a field name.',
  'Özellik tipi zorunludur.': 'Select a field type.',
  'Üretime başlanmış olan siparişler iptal edilemez.':
    'Orders cannot be cancelled once production starts.',
  'Bu sipariş üretime alınamaz.': 'Production cannot be started for this order.',
  'Sipariş bozuk olarak işaretlenemez.': 'This order cannot be marked as defective.',
  'Üretimi tamamlanacak sipariş önce üretimde olmalıdır.':
    'Start production before marking it complete.',
  'Bu sipariş teslim edilemez.': 'This order is not ready for delivery.',
  'Sipariş teslim edilmeden onaylanamaz.': 'The order must be delivered before approval.',
  'Sipariş teslim edilmeden hata bildirilemez.':
    'The order must be delivered before you can report a defect.',
  'Sipariş teslim edilmeden eksik bildirilemez.':
    'The order must be delivered before you can report missing items.',
  'Sipariş DOĞRU olarak onaylanmadan kargolanamaz.':
    'Approve the order before marking it as shipped.',
  'Etsy entegrasyonu Pro ve Enterprise planlarında kullanılabilir.':
    'Etsy integration is available on the Pro and Enterprise plans.',
  'Etsy API anahtarları yapılandırılmamış.': 'Etsy API keys are not configured.',
  'Bu e-posta adresi kayıtlıysa şifre sıfırlama bağlantısı gönderildi. Gelen kutunuzu ve spam klasörünü kontrol edin.':
    'If this email is registered, a reset link has been sent. Check your inbox and spam folder.',
  'Şifre sıfırlama şu anda kullanılamıyor. Lütfen destek ile iletişime geçin.':
    'Password reset is currently unavailable. Please contact support.',
  'Şifre sıfırlama bağlantısı geçersiz veya süresi dolmuş. Lütfen yeni bir bağlantı isteyin.':
    'This reset link is invalid or has expired. Please request a new one.',
  'Şifreniz güncellendi. Yeni şifrenizle giriş yapabilirsiniz.':
    'Your password has been updated. You can now sign in.',
  'Yönetici hesapları için sıfırlama bağlantısı oluşturulamaz.':
    'Reset links cannot be created for administrator accounts.',
  'Bu hesap aktif olmadığı için sıfırlama bağlantısı oluşturulamaz.':
    'This account is not active, so a reset link cannot be created.',
  'Üretime alınmış veya tamamlanmış sipariş düzenlenemez.':
    'Orders cannot be edited once production has started.',
  'Bu kullanıcının tamamlanmamış siparişleri var. Önce bu siparişler kargolanmalı veya iptal edilmeli.':
    'This user has unfinished orders. They must be shipped or cancelled first.',
  'Aktif Etsy bağlantınız yok. Lütfen mağazanızı yeniden bağlayın.':
    'You have no active Etsy connection. Please reconnect your shop.',
  'Etsy erişim izni geçersiz. Lütfen mağazanızı yeniden bağlayın.':
    'Etsy access is no longer valid. Please reconnect your shop.',
  "Etsy'den siparişler alınamadı. Lütfen biraz sonra tekrar deneyin.":
    'Could not get orders from Etsy. Please try again shortly.',
  "Etsy'den ürünler alınamadı. Lütfen biraz sonra tekrar deneyin.":
    'Could not get listings from Etsy. Please try again shortly.',
  'Kendi yönetici hesabınızı silemezsiniz.': 'You cannot delete your own administrator account.',
  'Silinmek istenen kullanıcı bulunamadı.': 'The user you tried to delete no longer exists.',
  'Kredi planı yalnızca satıcılara atanabilir.': 'Only sellers can be assigned a credit plan.',
  'Geçersiz abonelik planı seçimi!': 'Select a valid subscription plan.',
  'Plan seçimi boş olamaz!': 'Choose a plan.',
  'İptal edilebilecek ücretli bir planınız yok.': 'You have no paid plan to cancel.',
  'Alt plana geçiş yapılamaz.': 'You cannot switch to a lower plan.',
  'Geçersiz kredi paketi seçimi!': 'Select a valid credit package.',
  'Krediniz yetersiz! Sipariş oluşturmak için planınızı yükseltin veya ek kredi paketi alın.':
    'You need more credits to create an order. Upgrade your plan or buy credits.',
  'Sunucuda beklenmeyen bir hata oluştu. Lütfen daha sonra tekrar deneyiniz.':
    'An unexpected server error occurred. Please try again later.',
  'İşlem sırasında eşzamanlılık çakışması oluştu. Lütfen tekrar deneyiniz.':
    'The record changed. Refresh the page and try again.',
  'Çok fazla istek gönderdiniz. Lütfen kısa bir süre bekleyip tekrar deneyin.':
    'Too many requests. Please wait a moment and try again.',
  'İstek verisi eksik.': 'Required information is missing.',
  'Geçersiz istek.': 'Invalid request.',
  'Yetkisiz erişim.': 'Please sign in to continue.',
  'Bu işlem için yetkiniz yok.': 'You do not have permission to do this.',
  'Kullanıcı bulunamadı.': 'User not found.',
  'Geçersiz kullanıcı adı veya şifre!': 'Incorrect username or password.',
  'Şifre hatalı.': 'Incorrect password.',
  'Bu e-posta adresi zaten kullanımda!': 'This email address is already in use.',
  'Geçersiz veya şüpheli e-posta formatı!': 'Enter a valid email address.',
  'Kullanıcı adı boş olamaz.': 'Enter your username.',
  'Bu kullanıcı adı zaten alınmış!': 'This username is already taken.',
  'Kullanıcı adı sadece İngilizce küçük harfler, rakamlar ve alt çizgi (_) içerebilir, 3-15 karakter uzunluğunda olmalıdır!':
    'Use 3–15 lowercase English letters, numbers or underscores for your username.',
  'Kullanıcı adı ve şifre zorunludur!': 'Enter your username and password.',
  'Lütfen e-posta adresinizi doğrulayın!': 'Please verify your email address.',
  'E-posta adresi boş bırakılamaz.': 'Enter your email address.',
  'Geçersiz e-posta adresi formatı.': 'Enter a valid email address.',
  'Eski şifre hatalı!': 'Incorrect current password.',
  'Mevcut şifreniz hatalı!': 'Incorrect current password.',
  'Şifreler eşleşmiyor!': 'Passwords do not match.',
  'Yeni şifreler eşleşmiyor!': 'New passwords do not match.',
  'Şifre en az 8 karakter olmalıdır.': 'Your password must be at least 8 characters long.',
  'Şifre alanı boş olamaz!': 'Enter your password.',
  'Şifre boş bırakılamaz.': 'Enter your password.',
  'Kullanıcı adı boş bırakılamaz.': 'Enter your username.',
  'Lütfen tüm alanları doldurun!': 'Fill in all fields.',
  'Tüm alanlar doldurulmalıdır!': 'Fill in all fields.',
  'Geçersiz rol seçimi.': 'Select a valid role.',
  "Geçersiz rol! Sadece 'seller' veya 'mfr' olabilir.": 'Select a valid account type.',
  'Yetkisiz rol.': 'Your account type does not have access.',
  'Rol seçimi zorunludur.': 'Choose an account type.',
  'Bu kullanıcı zaten yönetici.': 'This user is already an administrator.',
  'Yalnızca aktif hesaplar yönetici yapılabilir.':
    'Only active accounts can be made administrators.',
  'Token ve Refresh Token zorunludur!': 'Please sign in again.',
  'Yenileme isteği verisi eksik.': 'Please sign in again.',
  'Geçersiz refresh token / Invalid refresh token': 'Invalid session. Please sign in again.',
  'Refresh token süresi dolmuş / Refresh token has expired':
    'Your session expired. Please sign in again.',
  'Kullanıcı bulunamadı / User not found': 'User not found.',
  'Kullanıcı bulunamadı. / User not found.': 'User not found.',
  'Kullanıcılardan biri bulunamadı.': 'One of the users could not be found.',
  'Bağlantı isteği bulunamadı.': 'Connection request not found.',
  'İstek zaten işlenmiş.': 'This request has already been processed.',
  'Kendinize bağlantı isteği gönderemezsiniz.': 'You cannot send a connection request to yourself.',
  'Bu kullanıcı zaten listenizde ekli.': 'You are already connected to this user.',
  'Bu kullanıcıya zaten beklemede olan bir bağlantı isteği gönderdiniz.':
    'You already have a pending request for this user.',
  'Bu kullanıcıdan size zaten gelen bir bağlantı isteği var. Lütfen gelen istekler bölümünden kabul edin.':
    'This user has already sent you a request. Accept it under incoming requests.',
  'Bağlantı yalnızca bir satıcı ile bir üretici arasında kurulabilir.':
    'A connection requires one seller and one manufacturer.',
  'Yalnızca satıcı veya üretici hesapları bağlantı kurabilir.':
    'Only sellers and manufacturers can connect.',
  'Yalnızca satıcı veya üretici hesaplarına bağlantı isteği gönderebilirsiniz.':
    'You can only send requests to sellers or manufacturers.',
  'Sadece bağlantınız olan kullanıcıların profillerini görüntüleyebilirsiniz.':
    'You can only view the profiles of your connections.',
  'Sipariş bulunamadı!': 'Order not found.',
  "Geçersiz sipariş ID'si.": 'Invalid order ID.',
  'Bu sipariş üzerinde işlem yapma yetkiniz yok.':
    'You do not have permission to manage this order.',
  'Geçersiz ürün verisi veya eksik ürün kodu!': 'Invalid product details or missing product code.',
  'Lütfen siparişin gönderileceği üreticiyi (Manufacturer) seçin!':
    'Select a manufacturer for this order.',
  'Katalog ürünü bulunamadı.': 'Catalog item not found.',
  "Geçersiz ürün ID'si.": 'Invalid product ID.',
  'Ürün kodu zorunludur!': 'Enter a product code.',
  'Ürüne atanacak üretici zorunludur!': 'Choose a manufacturer for this item.',
  'Bu ürün kodu kataloğunuzda zaten kayıtlı!': 'This product code is already in your catalog.',
  'Referans verilen katalog ürünü bulunamadı.': 'The linked catalog item was not found.',
  'Geçersiz durum bilgisi.': 'Invalid status.',
  'Geçersiz hedef durum!': 'Invalid target status.',
  'Geçersiz istek veya eksik durum (status) alanı.': 'Invalid request or missing status.',
  'Hedef durum bilgisi eksik.': 'Choose a new status.',
  'Bu sipariş için aktif bir iptal talebi bulunmuyor.':
    'No cancellation request is pending for this order.',
  'Bu sipariş için zaten aktif bir iptal talebi bulunuyor.':
    'A cancellation request is already pending for this order.',
  'Yalnızca üretimdeki siparişler için iptal talebi oluşturulabilir.':
    'Cancellation requests are only available for orders in production.',
  'Sipariş bulunamadı veya erişim yetkiniz yok.': 'Order not found or access denied.',
  'Üretimi tamamlanmış sipariş iptal edilemez.':
    'An order whose production is finished cannot be cancelled.',
  'Yalnızca bağlantılı olduğunuz üreticilere sipariş gönderebilirsiniz.':
    'You can only send orders to connected manufacturers.',
  'Geçersiz üretici kimliği.': 'Invalid manufacturer ID.',
  'Seçilen üretici bulunamadı veya geçersiz.': 'The selected manufacturer is unavailable.',
  'Üretici bulunamadı veya galerisi görüntülenemiyor.':
    'Manufacturer not found or gallery unavailable.',
  'Lütfen bir üretici (manufacturer) seçiniz.': 'Choose a manufacturer.',
  'Lütfen bir üretici seçiniz.': 'Choose a manufacturer.',
  'Alan adı boş bırakılamaz.': 'Enter a field name.',
  'Alan tipi seçimi zorunludur.': 'Select a field type.',
  "Geçersiz alan tipi. Sadece 'text' veya 'select' olabilir.": 'Choose a text field or a dropdown.',
  "Geçersiz özellik ID'si.": 'Invalid field ID.',
  'Geçersiz özellik verisi!': 'Invalid field details.',
  'Özellik bulunamadı!': 'Field not found.',
  'Ürün kodu boş bırakılamaz.': 'Enter a product code.',
  'Ürün/Sipariş kodu boş bırakılamaz.': 'Enter a product or order code.',
  'Geri bildirim başlığı boş bırakılamaz.': 'Enter a feedback subject.',
  'Geri bildirim mesajı boş bırakılamaz.': 'Enter a feedback message.',
  'En fazla 3 kategori/anahtar kelime seçebilirsiniz!': 'Select up to 3 categories or keywords.',
  'Ürün tanıtımı için en az 3, en fazla 10 görsel yüklemelisiniz!':
    'Upload 3 to 10 product images.',
  'Mağazanızı satıcılara göstermek için en az 3 ürün görseli yüklemelisiniz!':
    'Upload at least 3 product images to show your shop to sellers.',
  'Desteklenmeyen görsel türü! Lütfen yalnızca JPEG, PNG, GIF veya WEBP formatında bir görsel yükleyin.':
    'Upload a JPEG, PNG, GIF or WebP image.',
  'Geçersiz görsel formatı! Yalnızca JPEG, PNG, GIF veya WEBP formatındaki base64 verileri kabul edilir.':
    'The image must be a valid JPEG, PNG, GIF or WebP file.',
  'Görsel boyutu çok büyük! Lütfen en fazla 5 MB boyutunda bir görsel yükleyin.':
    'Upload an image no larger than 5 MB.',
  'Etsy bağlantısı henüz yapılandırılmamış. Lütfen sistem yöneticinizle iletişime geçin.':
    'Etsy is not configured. Contact your administrator.',
  'Belirtilen mağaza için aktif bir Etsy bağlantısı bulunamadı.':
    'This shop has no active Etsy connection.',
  'Kullanıcıya ait Etsy mağazası bulunamadı.': 'No Etsy shop was found for this account.',
  'Mağaza bilgisi eksik.': 'Shop details are missing.',
  'Etsy mağaza detayları alınamadı.': 'Could not get your Etsy shop details.',
  'OAuth URL alınamadı.': 'Could not get the Etsy sign-in link.',
  'Geçersiz yönlendirme adresi.': 'Invalid redirect URL.',
  'Eksik parametre. CallbackUrl ve FrontendUrl zorunludur.':
    'The callback and frontend URLs are required.',
  'Oturum süresi doldu. Lütfen tekrar giriş yapın.': 'Your session expired. Please sign in again.',
  'Sunucudan geçersiz veri biçimi alındı.':
    'The server returned an invalid response. Please try again.',
  'İşlem başarısız oldu.': 'The request failed. Please try again.',
  'Kullanıcı bulunamadı!': 'User not found.',
  'Geçersiz telefon numarası formatı!': 'Enter a valid phone number.',
  'Bağlantı kurulamadı. İnternet bağlantınızı kontrol edin.':
    'Could not connect. Check your internet connection.',
  'Kayıt bulunamadı.': 'Record not found.',
  'İstenen adres bulunamadı.': 'The requested address was not found.',
  'İstek zaman aşımına uğradı.': 'The request timed out.',
  'Şifre boş olamaz!': 'Enter your password.',
  'Yeni şifre boş olamaz!': 'Enter a new password.',
};

/** Metin sunucunun bilinen bir mesajı mı? Adres çubuğundan gelen metin ancak öyleyse gösterilir. */
export const isServerMessage = (message: string) => Object.hasOwn(english, message);

const fieldNames: Record<string, string> = {
  'Açıklama metni': 'Description',
  Adres: 'Address',
  'Alan adı': 'Field name',
  Biyografi: 'Bio',
  'Boyut/Uzunluk bilgisi': 'Size or length',
  'Geri bildirim başlığı': 'Feedback subject',
  'Geri bildirim mesajı': 'Feedback message',
  İsim: 'First name',
  'Kullanıcı adı': 'Username',
  Soyisim: 'Last name',
  Şehir: 'City',
  'Tanıtım metni': 'Bio',
  'Tarayıcı bilgisi': 'Browser details',
  'Üretici ID': 'Manufacturer ID',
  'Ürün kodu': 'Product code',
  'Ürün/Sipariş kodu': 'Product or order code',
};

export function currentLanguage(): Language {
  return typeof localStorage !== 'undefined' && localStorage.getItem('language') === 'en'
    ? 'en'
    : 'tr';
}

function statusMessage(status: number): string {
  switch (status) {
    case 400:
      return 'Geçersiz istek.';
    case 401:
      return 'Oturum süresi doldu. Lütfen tekrar giriş yapın.';
    case 402:
      return 'Krediniz yetersiz! Sipariş oluşturmak için planınızı yükseltin veya ek kredi paketi alın.';
    case 403:
      return 'Bu işlem için yetkiniz yok.';
    case 404:
      return 'Kayıt bulunamadı.';
    case 409:
      return 'İşlem sırasında eşzamanlılık çakışması oluştu. Lütfen tekrar deneyiniz.';
    case 429:
      return 'Çok fazla istek gönderdiniz. Lütfen kısa bir süre bekleyip tekrar deneyin.';
    default:
      return status >= 500
        ? 'Sunucuda beklenmeyen bir hata oluştu. Lütfen daha sonra tekrar deneyiniz.'
        : 'İşlem başarısız oldu.';
  }
}

export function extractErrorMessage(err: unknown, language: Language = currentLanguage()): string {
  const status = err instanceof Error && 'status' in err ? Number(err.status) : 0;
  let message = err instanceof Error ? err.message : typeof err === 'string' ? err : '';
  if (/^(Failed to fetch|Load failed|NetworkError|Network request failed)/i.test(message)) {
    message = 'Bağlantı kurulamadı. İnternet bağlantınızı kontrol edin.';
  }
  if (!message) message = statusMessage(status);
  if (language === 'tr') return message;
  if (Object.hasOwn(english, message)) return english[message];
  const limit = message.match(/^(.+) en fazla (\d+) karakter (?:olabilir|olmalıdır)[.!]$/);
  if (limit && Object.hasOwn(fieldNames, limit[1])) {
    return `${fieldNames[limit[1]]} cannot exceed ${limit[2]} characters.`;
  }
  if (message.includes('en az 8, en fazla 20 karakter')) return translations.en.passwordLengthError;
  if (message.startsWith('Geçersiz telefon numarası'))
    return english['Geçersiz telefon numarası formatı!'];
  if (message.startsWith('Resim yüklenirken hata')) return 'Could not load the image.';
  if (message.startsWith('Dosya okunurken hata')) return 'Could not read the file.';
  if (message.includes('boyutu çok büyük')) return 'Upload an image no larger than 5 MB.';
  if (message.includes('yetkiniz yok') || message.startsWith('Bu işlemi sadece'))
    return english['Bu işlem için yetkiniz yok.'];
  if (message.includes('planına sahipsiniz')) return 'You are already on this plan.';
  if (message.startsWith('Geçersiz durum bilgisi:')) return 'Invalid status.';
  if (message.startsWith('Sipariş eşitleme başarısız')) return 'Could not sync orders.';
  if (message.startsWith('Ürün eşitleme başarısız')) return 'Could not sync listings.';
  if (message.startsWith('Sadece ') && message.endsWith('ekleyebilirsiniz.'))
    return 'Choose a user with the other account type.';
  // Never expose an untranslated server message in English mode.
  return status || /[ğüşıöçİĞÜŞÖÇ]/.test(message) ? english[statusMessage(status)] : message;
}
