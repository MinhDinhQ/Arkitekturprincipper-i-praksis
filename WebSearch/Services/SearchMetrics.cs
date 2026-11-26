using System.Diagnostics.Metrics;
using Shared.Search;

namespace WebSearch.Services;

/// <summary>
/// Metrikker for søgningen (B1 og caching). Eksponeres på /metrics og hentes af Prometheus.
/// Navnene i Prometheus: search_requests_total{cache}, search_duration_seconds,
/// word_cache_hits_total, word_cache_misses_total, word_cache_words.
/// </summary>
public class SearchMetrics
{
    public const string MeterName = "SearchEngine.WebSearch";

    private readonly Counter<long> _requests;
    private readonly Histogram<double> _duration;
    private readonly Counter<long> _shardFailures;

    public SearchMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        // Cache-hit-rate = search_requests_total{cache="hit"} / search_requests_total
        _requests = meter.CreateCounter<long>("search_requests", "{search}", "Søgninger, opdelt på om svaret kom fra cachen");
        // B1: søgetid set fra brugeren (inkl. cache)
        _duration = meter.CreateHistogram<double>("search_duration", "s", "Tid for en søgning");
        // Fejlisolering: hvor ofte en shard ikke svarede, så brugeren fik et ufuldstændigt svar
        _shardFailures = meter.CreateCounter<long>("search_shard_failures", "{search}", "Søgninger, hvor en shard ikke svarede i tide");

        // Ordbogs-cachen: hvor ofte et ord kunne findes uden at spørge databasen
        meter.CreateObservableCounter("word_cache_hits", () => WordCache.TotalHits, "{word}", "Ord fundet i ordbogs-cachen");
        meter.CreateObservableCounter("word_cache_misses", () => WordCache.TotalMisses, "{word}", "Ord slået op i databasen");
        meter.CreateObservableGauge("word_cache_words", () => WordCache.TotalWords, "{word}", "Ord i ordbogs-cachen");
    }

    /// <summary>En shard svarede ikke i tide - søgningen gav et ufuldstændigt svar (search_shard_failures_total{shard})</summary>
    public void ShardFailed(string shard) =>
        _shardFailures.Add(1, new KeyValuePair<string, object?>("shard", shard));

    public void Searched(bool fromCache, TimeSpan duration)
    {
        _requests.Add(1, new KeyValuePair<string, object?>("cache", fromCache ? "hit" : "miss"));
        _duration.Record(duration.TotalSeconds, new KeyValuePair<string, object?>("cache", fromCache ? "hit" : "miss"));
    }
}
