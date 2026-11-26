using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Model;

namespace Shared.Search
{
    public class SearchLogic : ISearchLogic, IDisposable
    {
        IDatabase mDatabase;

        public SearchLogic(IDatabase database)
        {
            mDatabase = database;
        }

        public string Description => "én database";

        public void Dispose() => (mDatabase as IDisposable)?.Dispose();

        /* Perform search of documents containing words from query. The result will
         * contain details about amost maxAmount of documents.
         */
        public SearchResult Search(String[] query, int maxAmount)
        {
            List<string> ignored;

            DateTime start = DateTime.Now;

            // Convert words to wordids
            var wordIds = mDatabase.GetWordIds(query, out ignored);

            if (wordIds.Count == 0) // no words know in index
                 return new SearchResult(query, 0, new List<DocumentHit>(), ignored, DateTime.Now - start);
            // perform the search - get all docIds
            var docIds =  mDatabase.GetDocuments(wordIds);

            // get ids for the first maxAmount             
            var top = new List<int>();
            foreach (var p in docIds.GetRange(0, Math.Min(maxAmount, docIds.Count)))
                top.Add(p.Key);

            // compose the result.
            // Før: to databasekald PR. resultat (GetDocDetails + getMissing) = 200 kald ved 100 resultater.
            // Nu: tre kald i alt - dokumenterne, de manglende ord og ordenes navne hentes samlet.
            var docs = mDatabase.GetDocDetails(top);
            var missingIds = mDatabase.GetMissing(top, wordIds);
            var names = mDatabase.WordNames(wordIds);

            List<DocumentHit> docresult = new List<DocumentHit>();
            int idx = 0;
            foreach (var docId in top)
            {
                var hits = docIds[idx++].Value;
                if (!docs.TryGetValue(docId, out var doc)) continue;   // slettet imens
                var missing = missingIds.GetValueOrDefault(docId, new List<int>())
                    .Select(id => names.GetValueOrDefault(id, "?")).ToList();
                missing.AddRange(ignored);
                docresult.Add(new DocumentHit(doc, hits, missing));
            }

            return new SearchResult(query, docIds.Count, docresult, ignored, DateTime.Now - start);
        }
    }
}
