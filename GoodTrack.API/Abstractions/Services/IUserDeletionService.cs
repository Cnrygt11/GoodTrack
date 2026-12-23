using System.Threading;
using System.Threading.Tasks;

namespace GoodTrack.API.Abstractions.Services;

public interface IUserDeletionService
{
    /// <summary>
    /// Kullanıcıyı siler ve silinen kullanıcı adını döner. Tamamlanmamış siparişi olan kullanıcı silinmez;
    /// geçmiş siparişi olan hesap anonimleştirilir, karşı tarafın siparişleri korunur.
    /// </summary>
    Task<string> DeleteAsync(string userId, CancellationToken cancellationToken = default);
}
