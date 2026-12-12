using InWiki.Application.Email;

namespace InWiki.Api.Services;

/// <summary>Sends the emails waiting in <see cref="EmailQueue"/>, one at a time, in the background.</summary>
public sealed class EmailWorker(EmailQueue queue, IEmailSender sender, ILogger<EmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await sender.SendAsync(message, stoppingToken);
                logger.LogInformation("Sent \"{Subject}\" email", message.Subject);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The address isn't logged: logs are often shared when asking for help.
                logger.LogError(ex, "Couldn't send \"{Subject}\" email. Check the InWiki:Smtp settings", message.Subject);
            }
        }
    }
}
