using System;
using System.Collections.Generic;

namespace Shared.Model
{
    /*
     * A data class representing the result of a search.
     * Hits is the total number of documents containing at least one word from the query.
     * DocumentHits is the documents and the number of words from the query contained in the document - see
     * the class DocumentHit
     * Ignored contains words from the query not present in the document base.
     * TimeUsed is the timespan used to perform the search.
     * ServedBy identifies the SearchAPI instance that handled the request (used to
     * verify that the load balancer distributes the requests).
     */
    public class SearchResult
    {
        public SearchResult() { }

        public SearchResult(string[] query, int hits, List<DocumentHit> documentHits, List<string> ignored, TimeSpan timeUsed)
        {
            Query = query;
            Hits = hits;
            DocumentHits = documentHits;
            Ignored = ignored;
            TimeUsed = timeUsed;
        }

        public string[] Query { get; set; } = Array.Empty<string>();

        public int Hits { get; set; }

        public List<DocumentHit> DocumentHits { get; set; } = new();

        public List<string> Ignored { get; set; } = new();

        public TimeSpan TimeUsed { get; set; }

        public string? ServedBy { get; set; }
    }
}
