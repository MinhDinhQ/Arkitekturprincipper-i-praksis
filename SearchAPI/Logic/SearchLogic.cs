using SearchAPI.Data;
using Shared;
using Shared.Model;

namespace SearchAPI.Logic
{
    /// <summary>
    /// Den oprindelige søgelogik fra ConsoleSearch - nu flyttet ind i SearchAPI
    /// (y-skalering af koden). Søger i én database.
    /// </summary>
    public class SearchLogic : ISearchLogic
    {
        private readonly IDatabase mDatabase;

        public SearchLogic(IDatabase database)
        {
            mDatabase = database;
        }

        public Task<SearchResult> SearchAsync(string[] query, int maxAmount) =>
            Task.Run(() => Search(query, maxAmount));

        /* Perform search of documents containing words from query. The result will
         * contain details about amost maxAmount of documents.
         */
        public SearchResult Search(string[] query, int maxAmount)
        {
            List<string> ignored;

            DateTime start = DateTime.Now;

            // Convert words to wordids
            var wordIds = mDatabase.GetWordIds(query, out ignored);

            if (wordIds.Count == 0) // no words know in index
                return new SearchResult(query, 0, new List<DocumentHit>(), ignored, DateTime.Now - start);

            // perform the search - get all docIds
            var docIds = mDatabase.GetDocuments(wordIds);

            // get ids for the first maxAmount
            var top = new List<int>();
            foreach (var p in docIds.GetRange(0, Math.Min(maxAmount, docIds.Count)))
                top.Add(p.Key);

            // compose the result.
            // all the documentHit
            List<DocumentHit> docresult = new List<DocumentHit>();
            int idx = 0;
            foreach (var docId in top)
            {
                BEDocument? doc = mDatabase.GetDocDetails(docId);
                var hits = docIds[idx++].Value;
                if (doc == null) continue;

                var missing = mDatabase.WordsFromIds(mDatabase.getMissing(doc.mId, wordIds));
                missing.AddRange(ignored);
                docresult.Add(new DocumentHit(doc, hits, missing));
            }

            return new SearchResult(query, docIds.Count, docresult, ignored, DateTime.Now - start);
        }
    }
}
