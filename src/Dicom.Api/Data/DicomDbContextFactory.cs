using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dicom.Api.Data;

/// <summary>
/// Used by `dotnet ef migrations add/database update`. The connection string only needs to be
/// valid for `database update`; migrations themselves are generated offline.
/// </summary>
public sealed class DicomDbContextFactory : IDesignTimeDbContextFactory<DicomDbContext>
{
    public DicomDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__DicomStore")
            ?? "Host=localhost;Port=5432;Database=dicom;Username=dicom;Password=dicom";

        var options = new DbContextOptionsBuilder<DicomDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new DicomDbContext(options);
    }
}
