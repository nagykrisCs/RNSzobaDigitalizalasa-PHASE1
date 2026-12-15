namespace ZeissFileWatcher.Infrastructure.Configuration;

/// <summary>"Database" section of appsettings.json. The connection string itself is ConnectionStrings:MeasurementDb.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public const string ConnectionStringName = "MeasurementDb";

    /// <summary>
    /// Apply EF Core migrations at start-up. Only for the LOCAL development database (appsettings.Development.json).
    /// Must stay false in production: schema changes on Bosch systems need authorization.
    /// </summary>
    public bool ApplyMigrationsOnStartup { get; set; }
}
