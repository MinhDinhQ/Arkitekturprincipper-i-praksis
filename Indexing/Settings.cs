namespace Indexing;

/// <summary>En database med en del af søgeindekset (Z-skalering).</summary>
public record Shard(string Name, string ConnectionString);

/// <summary>
/// Forbindelser til databaser og RabbitMQ. Standardværdierne passer til docker-compose.yml
/// og kan overskrives med miljøvariabler (fx i Kubernetes).
/// </summary>
public static class Settings
{
    /// <summary>
    /// Katalog-databasen: statuslisten (delivery) og hvilken shard hver person ligger i (shard_map).
    /// </summary>
    public static string Catalog =>
        Environment.GetEnvironmentVariable("CATALOG")
        ?? Environment.GetEnvironmentVariable("POSTGRES")
        ?? "Host=localhost;Port=5433;Username=search;Password=search;Database=search";

    /// <summary>
    /// Søgeindekset er delt op i shards - én Postgres pr. shard (Z-skalering pr. person).
    /// SHARDS = forbindelser adskilt af '|'. SHARD_COUNT = brug kun de første N (til målinger).
    /// </summary>
    public static IReadOnlyList<Shard> Shards
    {
        get
        {
            var connections = Environment.GetEnvironmentVariable("SHARDS") is { Length: > 0 } list
                ? list.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : new[] { 5441, 5442, 5443 }
                    .Select(port => $"Host=localhost;Port={port};Username=search;Password=search;Database=search")
                    .ToArray();
            var count = int.TryParse(Environment.GetEnvironmentVariable("SHARD_COUNT"), out var n)
                ? Math.Clamp(n, 1, connections.Length)
                : connections.Length;
            return connections.Take(count).Select((c, i) => new Shard($"shard-{i + 1}", c)).ToList();
        }
    }

    public static string RabbitHost => Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
    public static int RabbitPort => int.Parse(Environment.GetEnvironmentVariable("RABBITMQ_PORT") ?? "5673");
    public static string RabbitUser => Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "search";
    public static string RabbitPassword => Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "search";

    /// <summary>Køen med mails, der skal indekseres.</summary>
    public const string IndexQueue = "index-files";
}
