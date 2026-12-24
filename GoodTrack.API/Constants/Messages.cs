namespace GoodTrack.API.Constants;

/// <summary>
/// Kullanıcıya dönen sistem mesajlarının tek kaynağı. Aynı durum her yerde aynı metinle
/// anlatılır; yazım tutarsızlıkları ve kopya mesajlar burada tekilleşir. Yeni mesaj eklerken
/// önce buradaki gruplara bakın; birden fazla yerde kullanılacak her mesaj buraya taşınmalıdır.
/// (İleride mesaj kodu + istemci tarafı çeviri (i18n) gerektiğinde de tek dönüşüm noktası burasıdır.)
/// </summary>
public static class Messages
{
    public static class Common
    {
        public const string MissingRequestData = "İstek verisi eksik.";
    }

    public static class Auth
    {
        public const string Unauthorized = "Yetkisiz erişim.";
        public const string Forbidden = "Bu işlem için yetkiniz yok.";
        public const string UserNotFound = "Kullanıcı bulunamadı.";
        public const string InvalidCredentials = "Geçersiz kullanıcı adı veya şifre!";
        public const string AccountInactive = "Bu hesap kullanıma kapalı. Lütfen destek ile iletişime geçin.";
        public const string WrongPassword = "Şifre hatalı.";
        public const string UsernameInUse = "Bu kullanıcı adı zaten alınmış!";
        public const string EmailInUse = "Bu e-posta adresi zaten kullanımda!";
        public const string InvalidEmailFormat = "Geçersiz veya şüpheli e-posta formatı!";
        public const string PasswordResetRequested = "Bu e-posta adresi kayıtlıysa şifre sıfırlama bağlantısı gönderildi. Gelen kutunuzu ve spam klasörünü kontrol edin.";
        public const string PasswordResetUnavailable = "Şifre sıfırlama şu anda kullanılamıyor. Lütfen destek ile iletişime geçin.";
        public const string PasswordResetInvalid = "Şifre sıfırlama bağlantısı geçersiz veya süresi dolmuş. Lütfen yeni bir bağlantı isteyin.";
        public const string PasswordResetAdminNotAllowed = "Yönetici hesapları için sıfırlama bağlantısı oluşturulamaz.";
        public const string PasswordResetInactiveUser = "Bu hesap aktif olmadığı için sıfırlama bağlantısı oluşturulamaz.";
        public const string UsernameRequired = "Kullanıcı adı boş olamaz.";
    }

    public static class Order
    {
        public const string NotFound = "Sipariş bulunamadı!";
        public const string NotEditable = "Üretime alınmış veya tamamlanmış sipariş düzenlenemez.";
        public const string InvalidId = "Geçersiz sipariş ID'si.";
        public const string NoPermission = "Bu sipariş üzerinde işlem yapma yetkiniz yok.";
        public const string InvalidProductData = "Geçersiz ürün verisi veya eksik ürün kodu!";
        public const string ManufacturerRequired = "Lütfen siparişin gönderileceği üreticiyi (Manufacturer) seçin!";
        public const string AlreadyCancelled = "Bu sipariş zaten iptal edilmiş.";
        public const string ChangedMeanwhile = "Sipariş siz düzenlerken değişti. Lütfen siparişi yeniden açıp tekrar deneyin.";
        public const string RequestAlreadyUsed = "Bu sipariş daha önce gönderilmiş. Lütfen sipariş listenizi kontrol edin.";
    }

    public static class Catalog
    {
        public const string NotFound = "Katalog ürünü bulunamadı.";
        public const string InvalidId = "Geçersiz ürün ID'si.";
        public const string CodeRequired = "Ürün kodu zorunludur!";
        public const string ManufacturerRequired = "Ürüne atanacak üretici zorunludur!";
        public const string DuplicateCode = "Bu ürün kodu kataloğunuzda zaten kayıtlı!";
    }

    public static class Connection
    {
        public const string RequestNotFound = "Bağlantı isteği bulunamadı.";
        public const string AlreadyProcessed = "İstek zaten işlenmiş.";
    }

    public static class Admin
    {
        public const string UserHasOpenOrders = "Bu kullanıcının tamamlanmamış siparişleri var. Önce bu siparişler kargolanmalı veya iptal edilmeli.";
    }

    public static class Credits
    {
        public const string Insufficient = "Krediniz yetersiz! Sipariş oluşturmak için planınızı yükseltin veya ek kredi paketi alın.";
        public const string NoPaidPlan = "İptal edilebilecek ücretli bir planınız yok.";
        public const string LimitExceeded = "Bu miktar kredi bakiyesi sınırını aşıyor.";
        public const string RequestAlreadyUsed = "Önceki kredi ekleme isteğiniz işlenmiş. Lütfen kullanıcının bakiyesini kontrol edin.";
    }

    public static class Etsy
    {
        public const string NoActiveConnection = "Aktif Etsy bağlantınız yok. Lütfen mağazanızı yeniden bağlayın.";
        public const string AccessRevoked = "Etsy erişim izni geçersiz. Lütfen mağazanızı yeniden bağlayın.";
        public const string OrdersUnavailable = "Etsy'den siparişler alınamadı. Lütfen biraz sonra tekrar deneyin.";
        public const string ListingsUnavailable = "Etsy'den ürünler alınamadı. Lütfen biraz sonra tekrar deneyin.";
    }

    public static class Image
    {
        /// <summary>Görsel boyut limiti aşıldığında; <paramref name="fieldName"/> ör. "Sipariş görseli".</summary>
        public static string TooLarge(string fieldName) => $"{fieldName} boyutu çok büyük! Maksimum 5MB desteklenmektedir.";
    }
}
