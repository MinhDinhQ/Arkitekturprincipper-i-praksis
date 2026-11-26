using System.Diagnostics;
using System.Text.Json;
using Shared.Search;
using Microsoft.Extensions.Caching.Distributed;
using Shared.Model;

namespace WebSearch.Services;

/// <summary>
/// Resultat-cache som en decorator: lægger sig uden om den rigtige søgning og implementerer
/// samme interface - hverken søgningen eller siden skal ændres for at få cache.
///
/// Søgeresultater huskes i <see cref="Ttl"/> (30 s) og deles af alle brugere. Et svar kan altså
/// højst være 30 s gammelt (eventual consistency) - langt under kravet om 5 minutter (K1).
///
/// Cachen er en <see cref="IDistributedCache"/>:
///  - med Redis (Kubernetes, flere web-pods): ÉN fælles cache for alle pods
///  - uden Redis (docker-compose, én instans): i hukommelsen
/// Svarer cachen ikke, søges der bare uden cache - cachen må aldrig få søgningen til at fejle.
/// </summary>
public class CachedSearchLogic(ISearchLogic inner, IDistributedCache cache, SearchMetrics metrics,
    string cacheKind, ILogger<CachedSearchLogic> log) : ISearchLogic, IDisposable
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    // Kaldes af ASP.NET Core, når brugerens session slutter - lukker forbindelserne til shards
    public void Dispose() => (inner as IDisposable)?.Dispose();

    public string Description => $"{inner.Description} · cache {Ttl.TotalSeconds:0} s ({cacheKind})";

    /// <summary>Kom det seneste svar fra cachen? (vises på siden)</summary>
    public bool LastFromCache { get; private set; }

    public SearchResult Search(string[] query, int maxAmount)
    {
        var watch = Stopwatch.StartNew();
        // Samme søgeord i samme rækkefølge og samme antal resultater = samme svar
        var key = $"search:{maxAmount}:{string.Join(' ', query)}";

        var result = TryGet(key);
        LastFromCache = result is not null;
        if (result is null)
        {
            result = inner.Search(query, maxAmount);
            // Et ufuldstændigt svar (en shard svarede ikke) gemmes IKKE - ellers ville det blive
            // vist i op til 30 s, selv efter shard'en er kommet op igen.
            if (result.IsPartial)
                foreach (var shard in result.FailedShards) metrics.ShardFailed(shard);
            else
                TrySet(key, result);
        }

        metrics.Searched(LastFromCache, watch.Elapsed);
        return result;
    }

    private SearchResult? TryGet(string key)
    {
        try
        {
            var bytes = cache.Get(key);
            return bytes is null ? null : CachedResult.Deserialize(bytes).ToSearchResult();
        }
        catch (Exception e)
        {
            log.LogWarning("Cachen svarer ikke ({Error}) - søger uden cache", e.Message);
            return null;
        }
    }

    private void TrySet(string key, SearchResult result)
    {
        try
        {
            cache.Set(key, CachedResult.From(result).Serialize(),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Ttl });
        }
        catch (Exception e)
        {
            log.LogWarning("Kunne ikke gemme i cachen ({Error})", e.Message);
        }
    }

    /// <summary>
    /// Søgeresultatet i en form, der kan gemmes som JSON i Redis
    /// (SearchResult og BEDocument fra den oprindelige kode kan ikke serialiseres direkte).
    /// </summary>
    private record CachedResult(string[] Query, int Hits, List<CachedHit> Documents, List<string> Ignored, double TimeUsedMs)
    {
        public static CachedResult From(SearchResult r) => new(r.Query, r.Hits,
            r.DocumentHits.Select(h => new CachedHit(h.Document.mId, h.Document.mUrl, h.Document.mIdxTime,
                h.Document.mCreationTime, h.NoOfHits, h.Missing)).ToList(),
            r.Ignored, r.TimeUsed.TotalMilliseconds);

        public SearchResult ToSearchResult() => new(Query, Hits,
            Documents.Select(d => new DocumentHit(
                new BEDocument { mId = d.Id, mUrl = d.Url, mIdxTime = d.IdxTime, mCreationTime = d.CreationTime },
                d.NoOfHits, d.Missing)).ToList(),
            Ignored, TimeSpan.FromMilliseconds(TimeUsedMs));

        public byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(this);
        public static CachedResult Deserialize(byte[] bytes) => JsonSerializer.Deserialize<CachedResult>(bytes)!;
    }

    private record CachedHit(int Id, string Url, string IdxTime, string CreationTime, int NoOfHits, List<string> Missing);
}
