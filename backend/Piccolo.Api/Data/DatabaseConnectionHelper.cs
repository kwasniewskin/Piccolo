using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Piccolo.Api.Data;

/// <summary>
/// Resolves database connection strings across local SQLite and cloud PostgreSQL (e.g. Neon),
/// including URI normalization for postgres:// and postgresql:// URLs.
/// </summary>
public static class DatabaseConnectionHelper
{
    public const string DefaultSqliteConnection = "Data Source=piccolo.db";

    public static string ResolveConnectionString(IConfiguration configuration)
    {
        var candidates = new[]
        {
            configuration.GetConnectionString("DefaultConnection"),
            configuration["DATABASE_URL"],
            Environment.GetEnvironmentVariable("DATABASE_URL"),
        };

        var raw = candidates.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
        return string.IsNullOrWhiteSpace(raw) ? DefaultSqliteConnection : raw;
    }

    public static bool IsPostgres(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            return false;

        var trimmed = connectionString.Trim();
        return trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("Host=", StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizePostgresConnectionString(string input)
    {
        var trimmed = input.Trim();
        if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var uri = new Uri(trimmed);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var parts = uri.UserInfo.Split(':', 2);
            builder.Username = Uri.UnescapeDataString(parts[0]);
            if (parts.Length == 2)
            {
                builder.Password = Uri.UnescapeDataString(parts[1]);
            }
        }

        if (!string.IsNullOrEmpty(uri.Query))
        {
            var query = uri.Query.TrimStart('?');
            foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=', 2);
                var key = Uri.UnescapeDataString(kv[0]).ToLowerInvariant();
                var value = kv.Length == 2 ? Uri.UnescapeDataString(kv[1]) : string.Empty;

                switch (key)
                {
                    case "sslmode":
                        if (TryParseSslMode(value, out var sslMode))
                            builder.SslMode = sslMode;
                        break;
                    case "channel_binding":
                        if (Enum.TryParse<ChannelBinding>(value, ignoreCase: true, out var channelBinding))
                            builder.ChannelBinding = channelBinding;
                        break;
                    case "application_name":
                        builder.ApplicationName = value;
                        break;
                    case "connect_timeout":
                        if (int.TryParse(value, out var timeout) && timeout >= 0)
                            builder.Timeout = timeout;
                        break;
                    case "pooling":
                        if (bool.TryParse(value, out var pooling))
                            builder.Pooling = pooling;
                        break;
                }
            }
        }

        return builder.ConnectionString;
    }

    private static bool TryParseSslMode(string value, out SslMode sslMode)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "disable":
                sslMode = SslMode.Disable;
                return true;
            case "allow":
                sslMode = SslMode.Allow;
                return true;
            case "prefer":
                sslMode = SslMode.Prefer;
                return true;
            case "require":
                sslMode = SslMode.Require;
                return true;
            case "verify-ca":
            case "verifyca":
                sslMode = SslMode.VerifyCA;
                return true;
            case "verify-full":
            case "verifyfull":
                sslMode = SslMode.VerifyFull;
                return true;
            default:
                sslMode = default;
                return false;
        }
    }
}
