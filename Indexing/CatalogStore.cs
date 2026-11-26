using Npgsql;

namespace Indexing;

/// <summary>Status for en udlevering - grundlaget for at bevise K1 og K3.</summary>
public record DeliveryStatus(string Delivery, long Total, long Indexed, long Failed, long Pending, double? SecondsToSearchable);

public record FailedMail(string Path, int Attempts, string? Error);

public record ShardStatus(string Shard, long Persons, long Mails);

/// <summary>
/// Katalog-databasen. Holder styr på arbejdet, ikke på selve søgeindekset:
///
/// - <c>delivery</c> (statuslisten): én række pr. afleveret mail med status
///   afleveret / indekseret / fejlet. Beviser K3 og måler K1.
/// - <c>shard_map</c> (katalog-baseret sharding): hvilken shard hver person ligger i.
///   En ny person placeres i den shard, der har færrest personer. Fordi placeringen er
///   gemt (og ikke beregnet med fx hash), kan en person senere flyttes til en ny shard.
///
/// Selve indekset ligger i shards (se <see cref="ShardStore"/>). Der er ingen fælles
/// transaktion på tværs af katalog og shard - i stedet er indekseringen idempotent:
/// gentages en besked, springes mailen over i shard'en, og statuslisten opdateres.
/// </summary>
public class CatalogStore : IDisposable
{
    public const string Delivered = "afleveret";
    public const string Indexed = "indekseret";
    public const string Failed = "fejlet";

    private readonly NpgsqlDataSource _db;

    public CatalogStore(string connectionString)
    {
        _db = NpgsqlDataSource.Create(connectionString);
    }

    public void EnsureSchema()
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();
        Execute(conn, tx, "SELECT pg_advisory_xact_lock(4711)");
        Execute(conn, tx, """
            CREATE TABLE IF NOT EXISTS delivery(
                path TEXT PRIMARY KEY,
                delivery TEXT NOT NULL,
                status TEXT NOT NULL,
                attempts INTEGER NOT NULL DEFAULT 0,
                error TEXT,
                delivered_at TIMESTAMPTZ NOT NULL DEFAULT now(),
                indexed_at TIMESTAMPTZ);
            ALTER TABLE delivery ADD COLUMN IF NOT EXISTS person TEXT;
            ALTER TABLE delivery ADD COLUMN IF NOT EXISTS shard TEXT;
            CREATE INDEX IF NOT EXISTS delivery_status_index ON delivery(status);

            CREATE TABLE IF NOT EXISTS shard_map(
                person TEXT PRIMARY KEY,
                shard TEXT NOT NULL,
                assigned_at TIMESTAMPTZ NOT NULL DEFAULT now());
            """);
        tx.Commit();
    }

    // ------------------------------------------------------------------ Shard-kortet

    /// <summary>
    /// Finder personens shard - eller placerer en ny person i den shard med færrest personer.
    ///
    /// Slås op i kataloget ved HVER mail (et hurtigt opslag på primærnøglen) i stedet for at blive
    /// husket i workeren. En husket placering kan blive forældet - fx hvis kataloget nulstilles
    /// eller en person flyttes - og så skriver workers den samme person til forskellige shards
    /// (det skete i vores Kubernetes-test: 9 mails endte i to shards).
    /// </summary>
    public string ShardFor(string person, IReadOnlyList<Shard> shards)
    {
        using (var conn = _db.OpenConnection())
        using (var find = new NpgsqlCommand("SELECT shard FROM shard_map WHERE person = @p", conn))
        {
            find.Parameters.AddWithValue("p", person);
            if (find.ExecuteScalar() is string existing) return existing;
        }
        return Assign(person, shards);
    }

    private string Assign(string person, IReadOnlyList<Shard> shards)
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();
        // Kun én worker ad gangen må placere nye personer
        Execute(conn, tx, "SELECT pg_advisory_xact_lock(4712)");

        using (var find = new NpgsqlCommand("SELECT shard FROM shard_map WHERE person = @p", conn, tx))
        {
            find.Parameters.AddWithValue("p", person);
            if (find.ExecuteScalar() is string existing) { tx.Commit(); return existing; }
        }

        var counts = shards.ToDictionary(s => s.Name, _ => 0L);
        using (var count = new NpgsqlCommand("SELECT shard, count(*) FROM shard_map GROUP BY shard", conn, tx))
        using (var reader = count.ExecuteReader())
            while (reader.Read())
                if (counts.ContainsKey(reader.GetString(0))) counts[reader.GetString(0)] = reader.GetInt64(1);

        var chosen = counts.OrderBy(c => c.Value).ThenBy(c => c.Key).First().Key;
        using (var insert = new NpgsqlCommand("INSERT INTO shard_map(person, shard) VALUES (@p, @s)", conn, tx))
        {
            insert.Parameters.AddWithValue("p", person);
            insert.Parameters.AddWithValue("s", chosen);
            insert.ExecuteNonQuery();
        }
        tx.Commit();
        return chosen;
    }

    // ------------------------------------------------------------------ Statuslisten

    /// <summary>
    /// Registrerer mails som "afleveret". Returnerer kun de NYE - mails, der er afleveret
    /// tidligere, springes over (kun nye mails indekseres, S1).
    /// </summary>
    public List<string> RegisterDelivered(IReadOnlyList<string> paths, string delivery)
    {
        var added = new List<string>();
        using var conn = _db.OpenConnection();
        foreach (var batch in paths.Chunk(5000))
        {
            using var cmd = new NpgsqlCommand("""
                INSERT INTO delivery(path, delivery, status)
                SELECT p, @delivery, 'afleveret' FROM unnest(@paths) AS p
                ON CONFLICT (path) DO NOTHING
                RETURNING path
                """, conn);
            cmd.Parameters.AddWithValue("delivery", delivery);
            cmd.Parameters.AddWithValue("paths", batch);
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) added.Add(reader.GetString(0));
        }
        return added;
    }

    /// <summary>
    /// Markerer en mail som indekseret og returnerer tiden fra aflevering til søgbar (K1).
    /// Kaldes EFTER mailen er gemt i sin shard.
    /// </summary>
    public double MarkIndexed(string path, string person, string shard)
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            INSERT INTO delivery(path, delivery, status, attempts, indexed_at, person, shard)
            VALUES (@path, 'ukendt', 'indekseret', 1, now(), @person, @shard)
            ON CONFLICT (path) DO UPDATE
                SET status = 'indekseret',
                    attempts = delivery.attempts + 1,
                    error = NULL,
                    indexed_at = COALESCE(delivery.indexed_at, now()),
                    person = @person,
                    shard = @shard
            RETURNING extract(epoch FROM indexed_at - delivered_at)::float8
            """, conn);
        cmd.Parameters.AddWithValue("path", path);
        cmd.Parameters.AddWithValue("person", person);
        cmd.Parameters.AddWithValue("shard", shard);
        return (double)cmd.ExecuteScalar()!;
    }

    /// <summary>
    /// Registrerer et mislykket forsøg. Returnerer true, når mailen har brugt alle sine
    /// forsøg og er markeret som "fejlet" - så skal den ikke prøves igen.
    /// </summary>
    public bool RecordFailure(string path, string error, int maxAttempts)
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            INSERT INTO delivery(path, delivery, status, attempts, error)
            VALUES (@path, 'ukendt', 'afleveret', 1, @error)
            ON CONFLICT (path) DO UPDATE
                SET attempts = delivery.attempts + 1,
                    error = @error,
                    status = CASE WHEN delivery.attempts + 1 >= @max THEN 'fejlet' ELSE delivery.status END
                -- En mail, der allerede er indekseret, må aldrig blive markeret som fejlet
                WHERE delivery.status <> 'indekseret'
            RETURNING status
            """, conn);
        cmd.Parameters.AddWithValue("path", path);
        cmd.Parameters.AddWithValue("error", error.Length > 500 ? error[..500] : error);
        cmd.Parameters.AddWithValue("max", maxAttempts);
        // Ingen række tilbage = mailen var allerede indekseret -> ikke en fejl
        return cmd.ExecuteScalar() as string == Failed;
    }

    /// <summary>Alle mails i en udlevering.</summary>
    public List<string> PathsInDelivery(string delivery)
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand("SELECT path FROM delivery WHERE delivery = @d", conn);
        cmd.Parameters.AddWithValue("d", delivery);
        using var reader = cmd.ExecuteReader();
        var result = new List<string>();
        while (reader.Read()) result.Add(reader.GetString(0));
        return result;
    }

    /// <summary>Fjerner en udlevering fra statuslisten.</summary>
    public int DeleteDelivery(string delivery)
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand("DELETE FROM delivery WHERE delivery = @d", conn);
        cmd.Parameters.AddWithValue("d", delivery);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Mails, der endnu ikke er indekseret. Med <paramref name="olderThan"/> kun dem, der har ventet
    /// mindst så længe - så mails, der lige er afleveret og stadig er på vej, ikke kommer med.
    /// </summary>
    public List<string> PendingPaths(TimeSpan? olderThan = null) => Query(
        $"SELECT path FROM delivery WHERE status = 'afleveret' " +
        $"AND delivered_at < now() - make_interval(secs => {(int)(olderThan?.TotalSeconds ?? 0)})",
        r => r.GetString(0));

    public List<DeliveryStatus> GetStatus() => Query("""
        SELECT delivery,
               count(*),
               count(*) FILTER (WHERE status = 'indekseret'),
               count(*) FILTER (WHERE status = 'fejlet'),
               count(*) FILTER (WHERE status = 'afleveret'),
               CASE WHEN count(*) FILTER (WHERE status = 'afleveret') = 0
                    THEN extract(epoch FROM max(indexed_at) - min(delivered_at))::float8 END
        FROM delivery
        GROUP BY delivery
        ORDER BY min(delivered_at)
        """, r => new DeliveryStatus(r.GetString(0), r.GetInt64(1), r.GetInt64(2), r.GetInt64(3), r.GetInt64(4),
                                     r.IsDBNull(5) ? null : r.GetDouble(5)));

    public List<FailedMail> GetFailed() => Query(
        "SELECT path, attempts, error FROM delivery WHERE status = 'fejlet' ORDER BY path LIMIT 50",
        r => new FailedMail(r.GetString(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetString(2)));

    public List<ShardStatus> GetShardStatus() => Query("""
        SELECT m.shard, count(DISTINCT m.person),
               (SELECT count(*) FROM delivery d WHERE d.shard = m.shard AND d.status = 'indekseret')
        FROM shard_map m GROUP BY m.shard ORDER BY m.shard
        """, r => new ShardStatus(r.GetString(0), r.GetInt64(1), r.GetInt64(2)));

    public List<string> Persons() => Query("SELECT person FROM shard_map ORDER BY person", r => r.GetString(0));

    public long IndexedCount() =>
        Query("SELECT count(*) FROM delivery WHERE status = 'indekseret'", r => r.GetInt64(0))[0];

    /// <summary>Tømmer statusliste og shard-kort - kun til målinger.</summary>
    public void Reset()
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand("TRUNCATE delivery, shard_map", conn);
        cmd.ExecuteNonQuery();
    }

    private List<T> Query<T>(string sql, Func<NpgsqlDataReader, T> map)
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand(sql, conn);
        using var reader = cmd.ExecuteReader();
        var result = new List<T>();
        while (reader.Read()) result.Add(map(reader));
        return result;
    }

    private static void Execute(NpgsqlConnection conn, NpgsqlTransaction tx, string sql)
    {
        using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.ExecuteNonQuery();
    }

    public void Dispose() => _db.Dispose();
}
