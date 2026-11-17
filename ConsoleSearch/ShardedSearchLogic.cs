using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Indexing;

namespace ConsoleSearch
{
    /// <summary>
    /// Søgning i et søgeindeks, der er delt op i shards pr. person (Z-skalering, løsning B).
    ///
    /// En sag består af mange personer, og en advokat søger i hele sagen. Derfor spørges
    /// ALLE shards parallelt (scatter), og svarene flettes til én resultatliste (gather).
    /// Hver shard søges med den oprindelige SearchLogic - selve søgealgoritmen er uændret.
    ///
    /// Ord- og dokument-id'er er lokale for hver shard, så der flettes på resultat-niveau:
    /// - Hits: summen, fordi hver mail kun ligger i én shard
    /// - DocumentHits: de samlet set bedste maxAmount (hver shard leverer sine bedste maxAmount)
    /// - Ignored: et ord er kun ukendt, hvis ingen shard kender det
    /// </summary>
    public class ShardedSearchLogic : ISearchLogic
    {
        private readonly List<(string Name, SearchLogic Logic)> _shards;

        public ShardedSearchLogic(IReadOnlyList<Shard> shards)
        {
            _shards = shards
                .Select(s => (s.Name, new SearchLogic(new DatabasePostgres(s.ConnectionString, WordCache.For(s.Name)))))
                .ToList();
        }

        public string Description => $"{_shards.Count} shards";

        public SearchResult Search(string[] query, int maxAmount)
        {
            var start = DateTime.Now;

            // Scatter: alle shards søges samtidig
            var results = Task.WhenAll(_shards.Select(s => Task.Run(() => s.Logic.Search(query, maxAmount))))
                .GetAwaiter().GetResult();

            // Gather: flet til én resultatliste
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

            return new SearchResult(query, hits, documents, ignored, DateTime.Now - start);
        }
    }
}
