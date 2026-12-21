using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Piccolo.Api.Data;

/// <summary>
/// Design-time factory used by `dotnet ef migrations` to generate PostgreSQL migrations
/// without requiring a live PostgreSQL server or touching SQLite configuration.
/// </summary>
public class PostgresAppDbContextFactory : IDesignTimeDbContextFactory<PostgresAppDbContext>
{
    public PostgresAppDbContext CreateDbContext(string[] args)
    {
        var rawConn = Environment.GetEnvironmentVariable("DATABASE_URL");
        var connStr = !string.IsNullOrWhiteSpace(rawConn) && DatabaseConnectionHelper.IsPostgres(rawConn)
            ? DatabaseConnectionHelper.NormalizePostgresConnectionString(rawConn)
            : "Host=localhost;Database=piccolo;Username=postgres;Password=postgres";

        var optionsBuilder = new DbContextOptionsBuilder<PostgresAppDbContext>();
        optionsBuilder.UseNpgsql(connStr);

        return new PostgresAppDbContext(optionsBuilder.Options);
    }
}
