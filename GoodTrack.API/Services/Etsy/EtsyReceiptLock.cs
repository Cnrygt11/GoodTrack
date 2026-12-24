using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GoodTrack.API.Services.Etsy;

/// <summary>
/// Aynı Etsy siparişinin ödeme ve iptal bildirimleri sırayla işlenir. Aksi halde iptal, henüz kaydedilmemiş
/// siparişi bulamaz ve iptal edilmiş sipariş üretimde kalır.
/// </summary>
internal static class EtsyReceiptLock
{
    private const int ReceiptLockCount = 64;

    private static readonly SemaphoreSlim[] ReceiptLocks =
        Enumerable.Range(0, ReceiptLockCount).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    public static async Task<IDisposable> AcquireAsync(string userId, string receiptId, CancellationToken cancellationToken)
    {
        var receiptLock = ReceiptLocks[(uint)HashCode.Combine(userId, receiptId) % ReceiptLockCount];
        await receiptLock.WaitAsync(cancellationToken);
        return new Releaser(receiptLock);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }
}
