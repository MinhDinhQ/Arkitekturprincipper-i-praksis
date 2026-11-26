using System.Collections.Generic;
using Shared.Model;

namespace Shared.Search
{
    public interface IDatabase
    {
        /// <summary>
        /// Get id's for words in [query]. [outIgnored] contains those word from query that is
        /// not present in any document.
        /// </summary>
        List<int> GetWordIds(string[] query, out List<string> outIgnored);

        /// <summary>
        /// Get document by its id
        /// </summary>
        BEDocument GetDocDetails(int docId);

        /// <summary>
        /// Perform the essential search for documents. It will return
        /// a list of KeyValuePairs - the key is the id of the
        /// document, and value is the number of words from the query
        /// contained in the document. The list is ordrered for descending value.
        /// </summary>
        List<KeyValuePair<int, int>> GetDocuments(List<int> wordIds);

        /// <summary>
        /// Return all ids of words, contained in [wordIds], but not
        /// present in the document with id [docId]
        /// </summary>
        List<int> getMissing(int docId, List<int> wordIds);

        /// <summary>
        /// Convert a list of word id's to a list of the value of the
        /// words
        /// </summary>
        List<string> WordsFromIds(List<int> wordIds);

        // ------------------------------------------------------------------
        // Batch-udgaver: hent oplysninger for ALLE resultater i ét kald i stedet for
        // to kald pr. resultat (100 resultater = 200 kald -> 3 kald).
        // Standardudgaverne nedenfor kalder bare de gamle metoder én ad gangen,
        // så DatabaseSqlite virker uændret. DatabasePostgres laver rigtige batch-kald.
        // ------------------------------------------------------------------

        /// <summary>Dokumenterne med de givne id'er (id -> dokument)</summary>
        Dictionary<int, BEDocument> GetDocDetails(IReadOnlyList<int> docIds)
        {
            var result = new Dictionary<int, BEDocument>();
            foreach (var id in docIds)
                if (GetDocDetails(id) is { } doc) result[id] = doc;
            return result;
        }

        /// <summary>For hvert dokument: de ord-id'er fra [wordIds], som dokumentet IKKE indeholder</summary>
        Dictionary<int, List<int>> GetMissing(IReadOnlyList<int> docIds, List<int> wordIds)
        {
            var result = new Dictionary<int, List<int>>();
            foreach (var id in docIds) result[id] = getMissing(id, wordIds);
            return result;
        }

        /// <summary>Ord-id -> ordet</summary>
        Dictionary<int, string> WordNames(List<int> wordIds)
        {
            var result = new Dictionary<int, string>();
            foreach (var id in wordIds)
                if (WordsFromIds(new List<int> { id }) is [var name]) result[id] = name;
            return result;
        }
    }
}