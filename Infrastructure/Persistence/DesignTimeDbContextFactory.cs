using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ZeissFileWatcher.Infrastructure.Persistence;

/// <summary>
/// Used only by the EF Core tools (dotnet ef migrations add / script). Needs no running database.
/// The connection string here is a placeholder; at runtime it always comes from configuration.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MeasurementDbContext>
{
    public MeasurementDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MeasurementDbContext>()
            .UseSqlServer("Server=localhost;Database=ZeissMeasurements;Integrated Security=true;TrustServerCertificate=true")
            .Options);
}
