using System.Collections.Generic;
using System.Threading;

namespace GoodTrack.API.Abstractions.Services;

public sealed record EmailMessage(string To, string Subject, string HtmlBody);

/// <summary>Gönderilecek e-postaların bellek içi kuyruğu; gönderimi EmailDispatchService yapar.</summary>
public interface IEmailQueue
{
    void Enqueue(EmailMessage message);
    IAsyncEnumerable<EmailMessage> ReadAllAsync(CancellationToken cancellationToken);
}
