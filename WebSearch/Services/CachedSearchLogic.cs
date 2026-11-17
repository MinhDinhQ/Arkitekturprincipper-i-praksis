using System.Diagnostics;
using ConsoleSearch;
using Microsoft.Extensions.Caching.Memory;

namespace WebSearch.Services;

/// <summary>
/// Resultat-cache som en decorator: lægger sig uden om den rigtige søgning og implementerer
/// samme interface - hverken søgningen eller siden skal ændres for at få cache.
///
/// Søgeresultater huskes i <see cref="Ttl"/> (30 s) og deles af alle brugere. Kortere TTL giver
/// friskere svar men færre cache-hits. 30 s er langt under kravet om, at nye mails skal være
/// søgbare inden for 5 minutter (K1) - et svar kan altså højst være 30 s gammelt (eventual consistency).
/// </summary>
public class CachedSearchLogic(ISearchLogic inner, IMemoryCache cache, SearchMetrics metrics) : ISearchLogic
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public string Description => $"{inner.Description} · cache {Ttl.TotalSeconds:0} s";

    /// <summary>Kom det seneste svar fra cachen? (vises på siden)</summary>
    public bool LastFromCache { get; private set; }

    public SearchResult Search(string[] query, int maxAmount)
    {
        var watch = Stopwatch.StartNew();
        // Samme søgeord i samme rækkefølge og samme antal resultater = samme svar
        var key = $"search:{maxAmount}:{string.Join(' ', query)}";

        LastFromCache = cache.TryGetValue(key, out SearchResult? result) && result is not null;
        if (!LastFromCache)
        {
            result = inner.Search(query, maxAmount);
            cache.Set(key, result, Ttl);
        }

        metrics.Searched(LastFromCache, watch.Elapsed);
        return result!;
    }
}
