using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Infrastructure.Configuration;
using ZeissFileWatcher.Infrastructure.Files;
using ZeissFileWatcher.Infrastructure.Persistence;

namespace ZeissFileWatcher.Infrastructure.Hosting;

public static class ServiceRegistration
{
    /// <summary>Registers everything except the hosted worker (so commands like --list can reuse it).</summary>
    public static IServiceCollection AddMeasurementTracking(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ProcessingOptions>(configuration.GetSection(ProcessingOptions.SectionName));
        services.Configure<MonitoringOptions>(configuration.GetSection(MonitoringOptions.SectionName));
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));

        var connectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                $"Connection string '{DatabaseOptions.ConnectionStringName}' is not set. Local development: " +
                $"dotnet user-secrets set \"ConnectionStrings:{DatabaseOptions.ConnectionStringName}\" \"...\"  " +
                $"Server/service: environment variable ConnectionStrings__{DatabaseOptions.ConnectionStringName}.");

        services.AddDbContext<MeasurementDbContext>(o => o.UseSqlServer(connectionString,
            sql => sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null)));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<TimestampResolver>();
        services.AddScoped<IMeasurementStore, EfMeasurementStore>();
        services.AddScoped<MeasurementFileProcessor>();

        services.AddSingleton<FileArchiver>();
        services.AddSingleton<IMeasurementFileSink, MeasurementFileSink>();
        services.AddSingleton<FolderWatcher>();
        return services;
    }
}
