using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using GoodTrack.API.Abstractions.Services;

namespace GoodTrack.API.Services;

public sealed class EmailQueue : IEmailQueue
{
    private const int Capacity = 200;

    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(Capacity);
    private readonly ILogger<EmailQueue> _logger;

    public EmailQueue(ILogger<EmailQueue> logger) => _logger = logger;

    public void Enqueue(EmailMessage message)
    {
        if (!_channel.Writer.TryWrite(message))
        {
            _logger.LogError("Email queue is full; message dropped.");
        }
    }

    public IAsyncEnumerable<EmailMessage> ReadAllAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>Kuyruktaki e-postaları sırayla gönderir. Tek bir gönderim hatası sonraki mesajları durdurmaz.</summary>
public sealed class EmailDispatchService : BackgroundService
{
    private readonly IEmailQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailDispatchService> _logger;

    public EmailDispatchService(IEmailQueue queue, IServiceScopeFactory scopeFactory, ILogger<EmailDispatchService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IEmailService>()
                    .SendEmailAsync(message.To, message.Subject, message.HtmlBody);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Queued email could not be sent.");
            }
        }
    }
}
