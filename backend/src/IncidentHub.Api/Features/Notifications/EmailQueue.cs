using System.Threading.Channels;

namespace IncidentHub.Api.Features.Notifications;

/// <summary>A wake-up signal for the email background worker.</summary>
public sealed class EmailQueue
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Signal() => _channel.Writer.TryWrite(true);

    public async Task WaitForSignalAsync(CancellationToken cancellationToken)
    {
        await foreach (var _ in _channel.Reader.ReadAllAsync(cancellationToken))
        {
            return;
        }
    }
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken);
}

/// <summary>
/// Default sender: writes the email to the application log. Connect a real
/// SMTP or email provider by replacing this registration, no other code
/// has to change.
/// </summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        logger.LogInformation("Email queued for delivery to {To}: {Subject}", to, subject);
        return Task.CompletedTask;
    }
}
