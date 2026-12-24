using System;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Abstractions.Services;

namespace GoodTrack.API.Tests;

/// <summary>Depoları taklit eden testlerde işi veritabanı işlemi açmadan doğrudan çalıştırır.</summary>
internal sealed class DirectTransactionRunner : ITransactionRunner
{
    public Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken = default) => work();
}
