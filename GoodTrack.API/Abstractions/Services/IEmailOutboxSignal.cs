using System;
using System.Threading;
using System.Threading.Tasks;

namespace GoodTrack.API.Abstractions.Services;

/// <summary>Kaydedilen e-postanın bekletilmeden gönderilmesi için arka plandaki göndericiyi uyandırır.</summary>
public interface IEmailOutboxSignal
{
    /// <summary>E-posta veritabanına yazıldıktan SONRA çağrılır.</summary>
    void Notify();

    /// <summary>Uyandırılana veya süre dolana kadar bekler. Süre null ise yalnız uyandırılınca döner.</summary>
    Task WaitAsync(TimeSpan? timeout, CancellationToken cancellationToken);
}
