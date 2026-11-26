#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Shared.Search
{
    /// <summary>
    /// Fælles cache af ordbogen (ord -> id) for én shard - deles af alle brugere.
    ///
    /// Erstatter den oprindelige løsning, hvor hver bruger indlæste HELE ordbogen
    /// (ca. 390.000 ord fordelt på 3 shards) og aldrig opdaterede den (scenarie S8).
    ///
    /// - Kendte ord huskes for evigt: et ords id ændrer sig aldrig.
    /// - Ukendte ord slås op i databasen. Svaret "findes ikke" huskes kun i 30 sekunder,
    ///   så ord fra nye udleveringer kan findes kort efter, de er indekseret.
    /// - Nulstilles shard'en (nye id'er), skifter dens "generation", og cachen tømmes.
    /// </summary>
    public class WordCache
    {
        public static readonly TimeSpan UnknownTtl = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan GenerationCheck = TimeSpan.FromSeconds(30);

        // Én cache pr. shard, fælles for hele processen (alle brugere)
        private static readonly ConcurrentDictionary<string, WordCache> PerShard = new();
        public static WordCache For(string shardName) => PerShard.GetOrAdd(shardName, _ => new WordCache());

        // Til metrikker: summeret over alle shards
        private static long _hits, _misses;
        public static long TotalHits => Interlocked.Read(ref _hits);
        public static long TotalMisses => Interlocked.Read(ref _misses);
        public static long TotalWords => PerShard.Values.Sum(c => (long)c._known.Count);

        private readonly ConcurrentDictionary<string, int> _known = new();
        private readonly ConcurrentDictionary<string, DateTime> _unknownUntil = new();
        private string? _generation;
        private DateTime _nextGenerationCheck = DateTime.MinValue;
        private readonly object _generationLock = new();

        /// <param name="lookup">slår ord op i databasen: ord -> id for dem, der findes</param>
        /// <param name="generation">shard'ens generation (skifter, når den nulstilles)</param>
        public List<int> GetWordIds(string[] query, out List<string> ignored,
            Func<IReadOnlyList<string>, Dictionary<string, int>> lookup, Func<string?> generation)
        {
            EnsureSameGeneration(generation);

            var now = DateTime.UtcNow;
            var toLookup = query
                .Where(w => !_known.ContainsKey(w)
                            && !(_unknownUntil.TryGetValue(w, out var until) && until > now))
                .Distinct()
                .ToList();

            Interlocked.Add(ref _hits, query.Length - toLookup.Count);
            if (toLookup.Count > 0)
            {
                Interlocked.Add(ref _misses, toLookup.Count);
                var found = lookup(toLookup);
                foreach (var w in toLookup)
                {
                    if (found.TryGetValue(w, out var id)) { _known[w] = id; _unknownUntil.TryRemove(w, out _); }
                    else _unknownUntil[w] = now + UnknownTtl;
                }
            }

            var result = new List<int>();
            ignored = new List<string>();
            foreach (var w in query)
            {
                if (_known.TryGetValue(w, out var id)) result.Add(id);
                else ignored.Add(w);
            }
            return result;
        }

        private void EnsureSameGeneration(Func<string?> generation)
        {
            if (DateTime.UtcNow < _nextGenerationCheck) return;
            lock (_generationLock)
            {
                if (DateTime.UtcNow < _nextGenerationCheck) return;
                var current = generation();
                if (_generation != null && current != _generation)
                {
                    // Shard'en er nulstillet - ordenes id'er er ikke længere gyldige
                    _known.Clear();
                    _unknownUntil.Clear();
                }
                _generation = current;
                _nextGenerationCheck = DateTime.UtcNow + GenerationCheck;
            }
        }
    }
}
