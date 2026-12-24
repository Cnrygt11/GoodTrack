using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using GoodTrack.API.Abstractions.Services;

namespace GoodTrack.API.Services;

public sealed class EmailOutboxSignal : IEmailOutboxSignal
{
    /// <summary>Tek yer yeterlidir: gönderici uyanınca bekleyen bütün e-postalara bakar.</summary>
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify() => _channel.Writer.TryWrite(true);

    public async Task WaitAsync(TimeSpan? timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout != null) limit.CancelAfter(timeout.Value);
        try
        {
            await _channel.Reader.ReadAsync(limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Süre doldu: sıradaki denemenin zamanı geldi.
        }
    }
}
