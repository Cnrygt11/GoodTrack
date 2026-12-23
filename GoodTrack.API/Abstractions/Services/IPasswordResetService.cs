using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.DTOs.Auth;

namespace GoodTrack.API.Abstractions.Services;

public interface IPasswordResetService
{
    /// <summary>
    /// Adres kayıtlıysa tek kullanımlık sıfırlama bağlantısını e-posta kuyruğuna ekler. Adresin kayıtlı
    /// olmaması çağırana bildirilmez. E-posta altyapısı yapılandırılmamışsa iş kuralı hatası verir.
    /// </summary>
    Task RequestAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Yöneticinin kullanıcıya kendisinin ileteceği tek kullanımlık sıfırlama token'ını üretir. E-posta
    /// ayarlarına bağlı değildir. Aynı kullanıcı için üretilmiş önceki bağlantıyı geçersiz kılar.
    /// </summary>
    Task<PasswordResetLinkResponse> CreateForUserAsync(string username, CancellationToken cancellationToken = default);

    /// <summary>Token'ı tüketir, yeni şifreyi yazar ve kullanıcının bütün oturumlarını kapatır.</summary>
    Task ResetAsync(string token, string newPassword, string confirmNewPassword, CancellationToken cancellationToken = default);
}
