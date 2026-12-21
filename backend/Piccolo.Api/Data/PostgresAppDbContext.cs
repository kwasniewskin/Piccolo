using Microsoft.EntityFrameworkCore;

namespace Piccolo.Api.Data;

/// <summary>
/// PostgreSQL-specific DbContext subclass so EF Core maintains a separate migration history
/// under Migrations/Postgres without disturbing existing SQLite migrations.
/// </summary>
public class PostgresAppDbContext : AppDbContext
{
    public PostgresAppDbContext(DbContextOptions<PostgresAppDbContext> options) : base(options)
    {
    }
}
