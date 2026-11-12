using Shared;
using Shared.Model;

namespace SearchAPI.Logic
{
    /// <summary>
    /// Opgave 6.1 - opsplitning af data på rækkeniveau. Hvert dokument er
    /// indekseret i præcis én database (shard). Søgningen sendes til alle
    /// shards parallelt (scatter), og resultaterne flettes (gather).
    ///
    /// Bemærk: ord- og dokument-id'er er lokale for hver shard, så der flettes
    /// på SearchResult-niveau - ikke på id-niveau.
    /// </summary>
    public class ShardedSearchLogic : ISearchLogic
    {
        private readonly IReadOnlyList<ISearchLogic> _shards;

        public ShardedSearchLogic(IReadOnlyList<ISearchLogic> shards)
        {
            if (shards.Count == 0) throw new ArgumentException("Mindst én shard er påkrævet");
            _shards = shards;
        }

        public async Task<SearchResult> SearchAsync(string[] query, int maxAmount)
        {
            var start = DateTime.Now;

            // Scatter: hver shard returnerer sine egne top-maxAmount dokumenter.
            var results = await Task.WhenAll(_shards.Select(s => s.SearchAsync(query, maxAmount)));

            return Merge(query, maxAmount, results, DateTime.Now - start);
        }

        /// <summary>
        /// Gather: flet resultaterne fra alle shards.
        /// - Hits: summen, da et dokument kun findes i én shard.
        /// - DocumentHits: de samlet set bedste maxAmount (sorteret efter antal hits).
        ///   Det er nok at hver shard leverer sine top-maxAmount.
        /// - Ignored: et ord er kun ignoreret hvis det ikke findes i nogen shard.
        /// </summary>
        public static SearchResult Merge(string[] query, int maxAmount, IReadOnlyList<SearchResult> results, TimeSpan timeUsed)
        {
            var hits = results.Sum(r => r.Hits);

            var documents = results
                .SelectMany(r => r.DocumentHits)
                .OrderByDescending(d => d.NoOfHits)
                .Take(maxAmount)
                .ToList();

            var ignored = results
                .Select(r => (IEnumerable<string>)r.Ignored)
                .Aggregate((a, b) => a.Intersect(b))
                .ToList();

            return new SearchResult(query, hits, documents, ignored, timeUsed);
        }
    }
}
