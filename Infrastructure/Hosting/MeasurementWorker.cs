using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Infrastructure.Configuration;
using ZeissFileWatcher.Infrastructure.Files;
using ZeissFileWatcher.Infrastructure.Persistence;

namespace ZeissFileWatcher.Infrastructure.Hosting;

/// <summary>
/// The background service: (optionally) prepares the local database, then watches the CALYPSO folders and
/// periodically closes measurements that never got an END. Runs under `dotnet run`, as a console app, or as a
/// Windows Service – no interactive session needed.
/// </summary>
public sealed class MeasurementWorker(
    FolderWatcher watcher,
    IServiceScopeFactory scopes,
    IOptions<DatabaseOptions> database,
    IOptions<MonitoringOptions> monitoring,
    ILogger<MeasurementWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Watching {Count} folder(s): {Folders} | after saving: {Action}",
            monitoring.Value.Folders.Count, string.Join(", ", monitoring.Value.Folders.Select(f => f.Path)), monitoring.Value.AfterProcessing);

        if (database.Value.ApplyMigrationsOnStartup)
            await MigrateWithRetryAsync(stoppingToken);

        var watching = watcher.RunAsync(stoppingToken);
        var staleCheck = CloseStaleLoopAsync(stoppingToken);
        await Task.WhenAll(watching, staleCheck);
    }

    /// <summary>Local development only (Database:ApplyMigrationsOnStartup). Waits for the database container to come up.</summary>
    private async Task MigrateWithRetryAsync(CancellationToken ct)
    {
        for (var attempt = 1; !ct.IsCancellationRequested; attempt++)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<MeasurementDbContext>().Database.MigrateAsync(ct);
                logger.LogInformation("Database schema is up to date.");
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && attempt < 10)
            {
                logger.LogWarning("DATABASE not reachable yet (attempt {Attempt}): {Message}", attempt, ex.GetBaseException().Message);
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    private async Task CloseStaleLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(monitoring.Value.StaleCheckInterval);
        try
        {
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<MeasurementFileProcessor>().CloseStaleMeasurementsAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning("Stale-measurement check failed: {Message}", ex.GetBaseException().Message);
                }
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }
}
