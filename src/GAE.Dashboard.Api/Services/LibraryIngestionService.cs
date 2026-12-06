using GAE.Engine.WorldForge;
using Npgsql;

namespace GAE.Dashboard.Api.Services;

/// <summary>Runs durable source imports inside the existing dashboard process.</summary>
public sealed class LibraryIngestionService(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<LibraryIngestionService> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue<bool>("FirstContact:Enabled") || !config.GetValue<bool>("FirstContact:Library:Enabled"))
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<FirstContactStore>();
                var wiki = scope.ServiceProvider.GetRequiredService<ILibraryWikiReader>();
                if (await store.ProcessLibraryJobAsync(wiki, stoppingToken))
                    continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (PostgresException error)
            {
                logger.LogWarning("Library database operation failed with SQL state {SqlState} at position {Position}. Expired import leases are eligible for retry.",
                    error.SqlState, error.Position);
            }
            catch (Exception error)
            {
                logger.LogWarning("Library worker encountered {ExceptionType}. Expired import leases are eligible for retry.",
                    error.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }
}
