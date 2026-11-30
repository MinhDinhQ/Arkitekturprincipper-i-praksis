#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Indexing;

namespace Shared.Search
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
    ///
    /// Fejlisolering: hver shard har en timeout (<see cref="Timeout"/>). Svarer en shard ikke i tide
    /// eller fejler den, ventes der ikke på den - brugeren får svaret fra de andre shards, og
    /// resultatet markeres som ufuldstændigt (<see cref="SearchResult.FailedShards"/>).
    /// Uden timeout ville én langsom eller nede shard få HELE søgningen til at hænge.
    /// </summary>
    public class ShardedSearchLogic : ISearchLogic, IDisposable
    {
        /// <summary>Hvor længe der ventes på én shard. Kan ændres med miljøvariablen SHARD_TIMEOUT_MS.</summary>
        public static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(
            int.TryParse(Environment.GetEnvironmentVariable("SHARD_TIMEOUT_MS"), out var ms) ? ms : 2000);

        private readonly IReadOnlyList<Shard> _definitions;

        // Én søgning (og dermed én databaseforbindelse) pr. shard. Oprettes først, når der søges,
        // og hver for sig - så en shard, der er nede, ikke forhindrer søgning i de andre.
        private readonly SearchLogic?[] _logics;

        public ShardedSearchLogic(IReadOnlyList<Shard> shards)
        {
            _definitions = shards;
            _logics = new SearchLogic?[shards.Count];
        }

        public string Description => $"{_definitions.Count} shards";

        private SearchLogic Create(int i) => new(
            new DatabasePostgres(_definitions[i].ConnectionString, WordCache.For(_definitions[i].Name)));

        public void Dispose()
        {
            for (var i = 0; i < _logics.Length; i++)
            {
                _logics[i]?.Dispose();
                _logics[i] = null;
            }
        }

        public SearchResult Search(string[] query, int maxAmount)
        {
            var start = DateTime.Now;

            // Indekset gemmer alle ord med små bogstaver (se WordExtractor), så søgeordene gør det samme
            query = query.Select(w => w.ToLowerInvariant()).ToArray();

            // Scatter: alle shards søges samtidig. Hver opgave bruger shard'ens eksisterende
            // forbindelse eller opretter en ny - men gemmer den først, når søgningen er lykkedes.
            var current = (SearchLogic?[])_logics.Clone();
            var tasks = Enumerable.Range(0, _definitions.Count)
                .Select(i => Task.Run(() =>
                {
                    var logic = current[i] ?? Create(i);
                    try { return (Logic: logic, Result: logic.Search(query, maxAmount)); }
                    catch
                    {
                        if (current[i] is null) logic.Dispose();
                        throw;
                    }
                }))
                .ToArray();

            // Vent på alle - men højst Timeout. Shards, der ikke er færdige, springes over.
            try { Task.WhenAll(tasks).Wait(Timeout); }
            catch (AggregateException) { /* fejl håndteres pr. shard nedenfor */ }

            var results = new List<SearchResult>();
            var failed = new List<string>();
            for (var i = 0; i < tasks.Length; i++)
            {
                if (tasks[i].IsCompletedSuccessfully)
                {
                    _logics[i] = tasks[i].Result.Logic;
                    results.Add(tasks[i].Result.Result);
                    continue;
                }

                failed.Add(_definitions[i].Name);
                // Forbindelsen må ikke genbruges (den kan stadig være midt i et kald).
                // Næste søgning opretter en ny; den gamle lukkes, når kaldet er færdigt.
                _logics[i] = null;
                var old = current[i];
                tasks[i].ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully) t.Result.Logic.Dispose();
                    else old?.Dispose();
                }, TaskScheduler.Default);
            }

            // Gather: flet svarene fra de shards, der nåede at svare
            var hits = results.Sum(r => r.Hits);
            var documents = results
                .SelectMany(r => r.DocumentHits)
                .OrderByDescending(d => d.NoOfHits)
                .Take(maxAmount)
                .ToList();
            var ignored = results.Count == 0
                ? new List<string>()
                : results
                    .Select(r => (IEnumerable<string>)r.Ignored)
                    .Aggregate((a, b) => a.Intersect(b))
                    .ToList();

            return new SearchResult(query, hits, documents, ignored, DateTime.Now - start, failed);
        }
    }
}
