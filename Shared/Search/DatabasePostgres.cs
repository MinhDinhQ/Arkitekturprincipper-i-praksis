using System.Collections.Generic;
using System.Linq;


namespace Shared.Search;
using Shared;
using Shared.Model;
using Npgsql;


public class DatabasePostgres : IDatabase, System.IDisposable
{
    //private SqliteConnection _connection;
    private NpgsqlConnection _connection;

        private Dictionary<string, int> mWords = null;

        // Fælles ordbogs-cache (efter). Er den null, bruges den oprindelige løsning (før).
        private readonly WordCache _wordCache;

        public DatabasePostgres() : this(Paths.POSTGRES_DATABASE) { }

        // Bruges af ShardedSearchLogic: én forbindelse pr. shard og en fælles ordbogs-cache
        public DatabasePostgres(string connectionString, WordCache wordCache = null)
        {
            _wordCache = wordCache;
            _connection = new NpgsqlConnection(connectionString);

            _connection.Open();


        }

        private void Execute(string sql)
        {
            var cmd = _connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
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

            var selectCmd = _connection.CreateCommand();
            selectCmd.CommandText = sql;

            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var docId = reader.GetInt32(0);
                    var count = reader.GetInt32(1);

                    res.Add(new KeyValuePair<int, int>(docId, count));
                }
            }

            return res;
        }

        private string AsString(List<int> x) => $"({string.Join(',', x)})";



       

        private Dictionary<string, int> GetAllWords()
        {
            Dictionary<string, int> res = new Dictionary<string, int>();

            var selectCmd = _connection.CreateCommand();
            selectCmd.CommandText = "SELECT * FROM word";

            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var id = reader.GetInt32(0);
                    var w = reader.GetString(1);

                    res.Add(w, id);
                }
            }
            return res;
        }

        public BEDocument GetDocDetails(int docId)
        {

            var selectCmd = _connection.CreateCommand();
            selectCmd.CommandText = $"SELECT * FROM document where id = {docId}";

            using (var reader = selectCmd.ExecuteReader())
            {
                if (reader.Read())
                {
                    var id = reader.GetInt32(0);
                    var url = reader.GetString(1);
                    var idxTime = reader.GetString(2);
                    var creationTime = reader.GetString(3);

                    return new BEDocument { mId = id, mUrl = url, mIdxTime = idxTime, mCreationTime = creationTime };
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

            var selectCmd = _connection.CreateCommand();
            selectCmd.CommandText = sql;

            List<int> present = new List<int>();

            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var wordId = reader.GetInt32(0);
                    present.Add(wordId);
                }
            }
            var result = new List<int>(wordIds);
            foreach (var w in present)
                result.Remove(w);


            return result;
        }

        public List<string> WordsFromIds(List<int> wordIds)
        {
            List<string> result = new List<string>();

            if (wordIds.Count == 0)
                return result;
            var sql = "SELECT name FROM Word where ";
            sql += "id in " + AsString(wordIds);

            var selectCmd = _connection.CreateCommand();
            selectCmd.CommandText = sql;
            
            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var wordId = reader.GetString(0);
                    result.Add(wordId);
                }
            }
            return result;
        }

        public List<int> GetWordIds(string[] query, out List<string> outIgnored)
        {
            if (_wordCache != null)
                return _wordCache.GetWordIds(query, out outIgnored, LookupWords, CurrentGeneration);

            if (mWords == null)
                mWords = GetAllWords();
            var res = new List<int>();
            var ignored = new List<string>();

            foreach (var aWord in query)
            {
                if (mWords.ContainsKey(aWord))
                    res.Add(mWords[aWord]);
                else
                    ignored.Add(aWord);
            }
            outIgnored = ignored;
            return res;
        }

        // ---------------------------------------------------------------- Batch (ét kald for alle resultater)

        public Dictionary<int, BEDocument> GetDocDetails(IReadOnlyList<int> docIds)
        {
            var result = new Dictionary<int, BEDocument>();
            using var cmd = new NpgsqlCommand(
                "SELECT id, url, idxTime, creationTime FROM document WHERE id = ANY(@ids)", _connection);
            cmd.Parameters.AddWithValue("ids", docIds.ToArray());
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var id = reader.GetInt32(0);
                result[id] = new BEDocument { mId = id, mUrl = reader.GetString(1),
                    mIdxTime = reader.GetString(2), mCreationTime = reader.GetString(3) };
            }
            return result;
        }

        public Dictionary<int, List<int>> GetMissing(IReadOnlyList<int> docIds, List<int> wordIds)
        {
            // Start med "alle ord mangler" og fjern dem, dokumentet faktisk indeholder
            var result = docIds.ToDictionary(id => id, _ => new List<int>(wordIds));
            using var cmd = new NpgsqlCommand(
                "SELECT docId, wordId FROM occ WHERE docId = ANY(@docs) AND wordId = ANY(@words)", _connection);
            cmd.Parameters.AddWithValue("docs", docIds.ToArray());
            cmd.Parameters.AddWithValue("words", wordIds.ToArray());
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                if (result.TryGetValue(reader.GetInt32(0), out var missing))
                    missing.Remove(reader.GetInt32(1));
            return result;
        }

        public Dictionary<int, string> WordNames(List<int> wordIds)
        {
            var result = new Dictionary<int, string>();
            if (wordIds.Count == 0) return result;
            using var cmd = new NpgsqlCommand("SELECT id, name FROM word WHERE id = ANY(@ids)", _connection);
            cmd.Parameters.AddWithValue("ids", wordIds.ToArray());
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) result[reader.GetInt32(0)] = reader.GetString(1);
            return result;
        }

        // Slår kun de efterspurgte ord op (i stedet for at hente hele ordbogen)
        private Dictionary<string, int> LookupWords(IReadOnlyList<string> words)
        {
            var result = new Dictionary<string, int>();
            using var cmd = new NpgsqlCommand("SELECT id, name FROM word WHERE name = ANY(@names)", _connection);
            cmd.Parameters.AddWithValue("names", words.ToArray());
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                result[reader.GetString(1)] = reader.GetInt32(0);
            return result;
        }

        // Shard'ens generation - skifter, når den nulstilles (se ShardStore.Reset)
        private string CurrentGeneration()
        {
            try
            {
                using var cmd = new NpgsqlCommand("SELECT value FROM meta WHERE key = 'generation'", _connection);
                return cmd.ExecuteScalar() as string;
            }
            catch (PostgresException)
            {
                return null;   // meta-tabellen er ikke oprettet endnu (ældre shard)
            }
        }

        // Luk forbindelsen, når søgningen ikke bruges mere (ellers løber databasen tør for forbindelser)
        public void Dispose() => _connection.Dispose();
}
