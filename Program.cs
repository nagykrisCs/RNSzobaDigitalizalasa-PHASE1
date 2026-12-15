using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Infrastructure.Configuration;
using ZeissFileWatcher.Infrastructure.Files;
using ZeissFileWatcher.Infrastructure.Hosting;
using ZeissFileWatcher.Infrastructure.Persistence;

// =============================================================================================
// ZEISS CALYPSO measurement tracking – background service
//
//   dotnet run                          watch the folders continuously (Ctrl+C to stop)
//   dotnet run -- --once                process everything currently in the folders, then exit
//   dotnet run -- --list                show the latest measurements from the database
//   dotnet run -- --migrate             create / update the database schema (local development only!)
//   dotnet run -- --create-test-files   write a sample START + END file into the first folder
//
// Installed as a Windows Service it runs without a logged-in user (see README).
// Configuration: appsettings.json (+ appsettings.Development.json, user secrets, environment variables).
// =============================================================================================

var builder = Host.CreateApplicationBuilder(args);
var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "dev";

if (args.Contains("--version")) { Console.WriteLine(version); return 0; }

if (args.Contains("--create-test-files"))
{
    var folder = builder.Configuration.GetSection(MonitoringOptions.SectionName).Get<MonitoringOptions>()?.Folders.FirstOrDefault()
                 ?? throw new InvalidOperationException("No folder configured under Monitoring:Folders.");
    TestFiles.CreatePair(folder);
    return 0;
}

builder.Services.AddWindowsService(o => o.ServiceName = "ZEISS Measurement Tracking");
builder.Services.AddMeasurementTracking(builder.Configuration);

if (args.Contains("--list") || args.Contains("--migrate") || args.Contains("--once"))
{
    using var host = builder.Build();
    using var scope = host.Services.CreateScope();
    var ct = CancellationToken.None;

    if (args.Contains("--migrate"))
    {
        await scope.ServiceProvider.GetRequiredService<MeasurementDbContext>().Database.MigrateAsync(ct);
        Console.WriteLine("Database schema is up to date.");
    }
    if (args.Contains("--once"))
        await host.Services.GetRequiredService<FolderWatcher>().RunOnceAsync(ct);
    if (args.Contains("--list"))
        TestFiles.PrintTable(await scope.ServiceProvider.GetRequiredService<IMeasurementStore>().GetLatestAsync(50, ct));
    return 0;
}

builder.Services.AddHostedService<MeasurementWorker>();
using var app = builder.Build();
app.Services.GetRequiredService<ILogger<Program>>().LogInformation("ZEISS measurement tracking {Version} ({Environment})", version, builder.Environment.EnvironmentName);
await app.RunAsync();
return 0;
