using Npgsql;

namespace Indexing;

/// <summary>
/// Én shard af søgeindekset (Z-skalering). Hver shard er en selvstændig Postgres med de
/// samme tabeller som før (document, word, occ), men kun med mails fra nogle af personerne.
///
/// Id'er for dokumenter og ord tildeles af databasen - derfor kan flere workers skrive
/// samtidig (S2). Ord-id'er er lokale for hver shard, så søgningen fletter resultater
/// og ikke id'er.
/// </summary>
public class ShardStore : IDisposable
{
    private readonly NpgsqlDataSource _db;

    public ShardStore(Shard shard)
    {
        Shard = shard;
        _db = NpgsqlDataSource.Create(shard.ConnectionString);
    }

    public Shard Shard { get; }

    /// <summary>Opretter tabellerne, hvis de ikke findes. Sletter ALDRIG eksisterende data.</summary>
    public void EnsureSchema()
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();
        Execute(conn, tx, "SELECT pg_advisory_xact_lock(4711)");
        // person står sidst, så den eksisterende søgning (der læser kolonne 0-3) virker uændret
        Execute(conn, tx, """
            CREATE TABLE IF NOT EXISTS document(
                id SERIAL PRIMARY KEY,
                url TEXT NOT NULL UNIQUE,
                idxTime TEXT,
                creationTime TEXT,
                person TEXT);
            CREATE TABLE IF NOT EXISTS word(
                id SERIAL PRIMARY KEY,
                name TEXT NOT NULL UNIQUE);
            CREATE TABLE IF NOT EXISTS occ(
                wordId INTEGER NOT NULL REFERENCES word(id),
                docId INTEGER NOT NULL REFERENCES document(id));
            CREATE INDEX IF NOT EXISTS occ_word_index ON occ(wordId);
            CREATE INDEX IF NOT EXISTS occ_doc_index ON occ(docId);

            -- Generation: skifter, når shard'en nulstilles, så søgningens ordbogs-cache ved,
            -- at gamle ord-id'er ikke længere gælder
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            INSERT INTO meta(key, value) VALUES ('generation', gen_random_uuid()::text)
            ON CONFLICT (key) DO NOTHING;
            """);
        tx.Commit();
    }

    /// <summary>
    /// Indekserer én mail i én transaktion: dokumentet, nye ord og forekomster.
    /// Returnerer false, hvis mailen allerede var indekseret i denne shard
    /// (så kan samme besked behandles to gange uden dubletter).
    /// </summary>
    public bool IndexDocument(string path, ICollection<string> words, DateTime creationTime, string person)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return TryIndexDocument(path, words, creationTime, person);
            }
            catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.DeadlockDetected
                                                  or PostgresErrorCodes.SerializationFailure
                                              && attempt < 5)
            {
                // To workers indsatte de samme nye ord samtidig - prøv igen
                Thread.Sleep(20 * attempt);
            }
        }
    }

    private bool TryIndexDocument(string path, ICollection<string> words, DateTime creationTime, string person)
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();

        int docId;
        using (var cmd = new NpgsqlCommand("""
            INSERT INTO document(url, idxTime, creationTime, person) VALUES (@url, @idx, @created, @person)
            ON CONFLICT (url) DO NOTHING
            RETURNING id
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("url", path);
            cmd.Parameters.AddWithValue("idx", DateTime.Now.ToString());
            cmd.Parameters.AddWithValue("created", creationTime.ToString());
            cmd.Parameters.AddWithValue("person", person);
            if (cmd.ExecuteScalar() is not int id) return false;   // allerede indekseret
            docId = id;
        }

        var names = words.ToArray();
        if (names.Length > 0)
        {
            // Nye ord - sorteret, så samtidige workers låser i samme rækkefølge
            using (var cmd = new NpgsqlCommand("""
                INSERT INTO word(name)
                SELECT n FROM unnest(@names) AS n ORDER BY n
                ON CONFLICT (name) DO NOTHING
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue("names", names);
                cmd.ExecuteNonQuery();
            }

            using (var cmd = new NpgsqlCommand("""
                INSERT INTO occ(wordId, docId)
                SELECT id, @doc FROM word WHERE name = ANY(@names)
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue("doc", docId);
                cmd.Parameters.AddWithValue("names", names);
                cmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
        return true;
    }

    public long DocumentCount()
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand("SELECT count(*) FROM document", conn);
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>
    /// Sletter bestemte mails fra shard'en (dokument + forekomster). Ordene bliver stående -
    /// de fylder lidt, men et ords id må aldrig ændre sig, mens søgningen cacher det.
    /// </summary>
    public int DeleteDocuments(IReadOnlyList<string> paths)
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();
        using (var occ = new NpgsqlCommand(
            "DELETE FROM occ WHERE docId IN (SELECT id FROM document WHERE url = ANY(@paths))", conn, tx))
        {
            occ.Parameters.AddWithValue("paths", paths.ToArray());
            occ.ExecuteNonQuery();
        }
        int deleted;
        using (var doc = new NpgsqlCommand("DELETE FROM document WHERE url = ANY(@paths)", conn, tx))
        {
            doc.Parameters.AddWithValue("paths", paths.ToArray());
            deleted = doc.ExecuteNonQuery();
        }
        tx.Commit();
        return deleted;
    }

    /// <summary>Tømmer shard'en - kun til målinger.</summary>
    public void Reset()
    {
        using var conn = _db.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            TRUNCATE occ, document, word RESTART IDENTITY;
            UPDATE meta SET value = gen_random_uuid()::text WHERE key = 'generation';
            """, conn);
        cmd.ExecuteNonQuery();
    }

    private static void Execute(NpgsqlConnection conn, NpgsqlTransaction tx, string sql)
    {
        using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.ExecuteNonQuery();
    }

    public void Dispose() => _db.Dispose();
}
