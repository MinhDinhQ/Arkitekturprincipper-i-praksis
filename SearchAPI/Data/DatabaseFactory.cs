using Microsoft.Data.Sqlite;
using Npgsql;

namespace SearchAPI.Data
{
    /// <summary>
    /// Konfigurationen af én database (shard) - se "Databases" i appsettings.json.
    /// </summary>
    public class DatabaseOptions
    {
        public string Name { get; set; } = "";

        /// <summary>"sqlite" eller "postgres"</summary>
        public string Type { get; set; } = "sqlite";

        /// <summary>Sti til SQLite-filen eller en Postgres connection string.</summary>
        public string Connection { get; set; } = "";
    }

    /// <summary>
    /// Factory der afkobler resten af API'et fra den konkrete database-teknologi.
    /// </summary>
    public static class DatabaseFactory
    {
        public static IDatabase Create(DatabaseOptions options)
        {
            var name = string.IsNullOrWhiteSpace(options.Name) ? options.Connection : options.Name;

            switch (options.Type.ToLowerInvariant())
            {
                case "sqlite":
                    // Relative stier regnes fra repo-roden, uanset hvor API'et startes fra
                    var path = Shared.RepoPaths.Resolve(options.Connection);
                    if (!File.Exists(path))
                        throw new FileNotFoundException($"SQLite-databasen '{path}' findes ikke - kør indexeren først (scripts/index-medium.sh).");

                    var connectionString = new SqliteConnectionStringBuilder
                    {
                        DataSource = path,
                        Mode = SqliteOpenMode.ReadOnly
                    }.ConnectionString;
                    return new SqlDatabase(name, () => new SqliteConnection(connectionString));

                case "postgres":
                    var dataSource = NpgsqlDataSource.Create(options.Connection);
                    return new SqlDatabase(name, () => dataSource.CreateConnection());

                default:
                    throw new ArgumentException($"Ukendt databasetype '{options.Type}' (brug sqlite eller postgres)");
            }
        }
    }
}
