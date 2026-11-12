using System.Data.Common;
using Shared.Model;

namespace SearchAPI.Data
{
    /// <summary>
    /// Fælles implementation af IDatabase for SQLite og Postgres. De to gamle
    /// klasser (DatabaseSqlite og DatabasePostgres) var identiske bortset fra
    /// connection-typen, så den forskel er flyttet ud i en connection-factory
    /// (se DatabaseFactory).
    ///
    /// Klassen er trådsikker, så den kan bruges som singleton i API'et:
    /// der åbnes en (pooled) connection pr. kald, og ordbogen over ord caches
    /// read-only første gang den skal bruges.
    /// </summary>
    public class SqlDatabase : IDatabase
    {
        private readonly Func<DbConnection> _connectionFactory;
        private readonly Lazy<Dictionary<string, int>> _words;

        public SqlDatabase(string name, Func<DbConnection> connectionFactory)
        {
            Name = name;
            _connectionFactory = connectionFactory;
            _words = new Lazy<Dictionary<string, int>>(GetAllWords, LazyThreadSafetyMode.ExecutionAndPublication);
        }

        public string Name { get; }

        private DbConnection Open()
        {
            var connection = _connectionFactory();
            connection.Open();
            return connection;
        }

        // key is the id of the document, the value is number of search words in the document
        public List<KeyValuePair<int, int>> GetDocuments(List<int> wordIds)
        {
            var res = new List<KeyValuePair<int, int>>();

            /* Example sql statement looking for doc id's that
               contain words with id 2 and 3

               SELECT docId, COUNT(wordId) as count
                 FROM Occ
                WHERE wordId in (2,3)
             GROUP BY docId
             ORDER BY COUNT(wordId) DESC
             */

            var sql = "SELECT docId, COUNT(wordId) as count FROM Occ where ";
            sql += "wordId in " + AsString(wordIds) + " GROUP BY docId ";
            sql += "ORDER BY count DESC;";

            using var connection = Open();
            using var selectCmd = connection.CreateCommand();
            selectCmd.CommandText = sql;

            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var docId = Convert.ToInt32(reader.GetValue(0));
                    // COUNT er bigint i Postgres og integer i SQLite
                    var count = Convert.ToInt32(reader.GetValue(1));

                    res.Add(new KeyValuePair<int, int>(docId, count));
                }
            }

            return res;
        }

        private static string AsString(List<int> x) => $"({string.Join(',', x)})";

        private Dictionary<string, int> GetAllWords()
        {
            var res = new Dictionary<string, int>();

            using var connection = Open();
            using var selectCmd = connection.CreateCommand();
            selectCmd.CommandText = "SELECT id, name FROM word";

            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var id = Convert.ToInt32(reader.GetValue(0));
                    var w = reader.GetString(1);

                    res[w] = id;
                }
            }
            return res;
        }

        public BEDocument? GetDocDetails(int docId)
        {
            using var connection = Open();
            using var selectCmd = connection.CreateCommand();
            selectCmd.CommandText = $"SELECT id, url, idxTime, creationTime FROM document where id = {docId}";

            using (var reader = selectCmd.ExecuteReader())
            {
                if (reader.Read())
                {
                    return new BEDocument
                    {
                        mId = Convert.ToInt32(reader.GetValue(0)),
                        mUrl = reader.GetString(1),
                        mIdxTime = reader.GetString(2),
                        mCreationTime = reader.GetString(3)
                    };
                }
            }
            return null;
        }

        /* Return a list of id's for words; all them among wordIds, but not present in the document
         */
        public List<int> getMissing(int docId, List<int> wordIds)
        {
            var sql = "SELECT wordId FROM Occ where ";
            sql += "wordId in " + AsString(wordIds) + " AND docId = " + docId;
            sql += " ORDER BY wordId;";

            var present = new List<int>();

            using var connection = Open();
            using var selectCmd = connection.CreateCommand();
            selectCmd.CommandText = sql;

            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    present.Add(Convert.ToInt32(reader.GetValue(0)));
                }
            }
            var result = new List<int>(wordIds);
            foreach (var w in present)
                result.Remove(w);

            return result;
        }

        public List<string> WordsFromIds(List<int> wordIds)
        {
            var result = new List<string>();

            if (wordIds.Count == 0)
                return result;

            var sql = "SELECT name FROM Word where ";
            sql += "id in " + AsString(wordIds);

            using var connection = Open();
            using var selectCmd = connection.CreateCommand();
            selectCmd.CommandText = sql;

            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    result.Add(reader.GetString(0));
                }
            }
            return result;
        }

        public List<int> GetWordIds(string[] query, out List<string> outIgnored)
        {
            var words = _words.Value;
            var res = new List<int>();
            var ignored = new List<string>();

            foreach (var aWord in query)
            {
                if (words.TryGetValue(aWord, out var id))
                    res.Add(id);
                else
                    ignored.Add(aWord);
            }
            outIgnored = ignored;
            return res;
        }
    }
}
