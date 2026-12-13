using IncidentHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Features.Notifications;

/// <summary>
/// Sends pending emails from the database in the background, so a slow email
/// provider never blocks an API request. Failures are recorded and retried
/// up to three times.
/// </summary>
public sealed class EmailDispatchService(
    IServiceScopeFactory scopeFactory,
    EmailQueue queue,
    IEmailSender sender,
    ILogger<EmailDispatchService> logger) : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error)
            {
                logger.LogError(error, "Email dispatch failed.");
            }

            // Wake up on a new email, or retry every 10 seconds.
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            wait.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                await queue.WaitForSignalAsync(wait.Token);
            }
            catch (OperationCanceledException)
            {
                // Normal: either stopping or the retry timeout.
            }
        }
    }

    private async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var pending = await db.EmailNotifications
            .Where(n => n.Status == EmailStatus.Pending && n.Attempts < MaxAttempts)
            .OrderBy(n => n.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var notification in pending)
        {
            try
            {
                await sender.SendAsync(notification.RecipientEmail, notification.Subject, notification.Body, cancellationToken);
                notification.Status = EmailStatus.Sent;
                notification.SentAt = DateTimeOffset.UtcNow;
                notification.Attempts++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                notification.Attempts++;
                notification.LastError = error.Message.Length > 900 ? error.Message[..900] : error.Message;
                if (notification.Attempts >= MaxAttempts)
                {
                    notification.Status = EmailStatus.Failed;
                }

                logger.LogWarning(error, "Email to {To} failed (attempt {Attempt}).",
                    notification.RecipientEmail, notification.Attempts);
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
