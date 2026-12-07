using GAE.Engine.WorldForge;

namespace GAE.Dashboard.Api.Services;

/// <summary>Drains optional private announcer work using the dashboard's existing database and provider.</summary>
public sealed class CampaignAnnouncerService(IServiceScopeFactory scopes, IConfiguration config, ILogger<CampaignAnnouncerService> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!config.GetValue<bool>("FirstContact:Enabled") || !config.GetValue<bool>("FirstContact:Uncharted:Enabled")) return;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<FirstContactStore>().ProcessAnnouncerAsync(ct)) continue;
            }
            catch (Exception error) when (!ct.IsCancellationRequested && error is not OutOfMemoryException)
            {
                logger.LogWarning("The announcer encountered {ErrorType}. The understudy has the printed caption.", error.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(3), ct);
        }
    }
}
