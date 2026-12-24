using System;
using System.Threading;
using System.Threading.Tasks;

namespace GoodTrack.API.Abstractions.Services;

/// <summary>Birden çok kaydı tek veritabanı işleminde kesinleştirir: hepsi birlikte kalır veya birlikte geri alınır.</summary>
public interface ITransactionRunner
{
    /// <summary>
    /// <paramref name="work"/> bağlantı kopması veya eşzamanlı değişiklikte baştan çalıştırılabilir. Bu yüzden kayıtları
    /// kendi içinde okumalı, bildirim gibi geri alınamayan işler ise çağrıdan sonra yapılmalıdır.
    /// </summary>
    Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken = default);
}
