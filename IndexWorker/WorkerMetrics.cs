using System.Diagnostics.Metrics;
using Indexing;

namespace IndexWorker;

/// <summary>Resultatet af at indeksere én mail.</summary>
public record IndexResult(bool IsNew, double LagSeconds, string Shard);

/// <summary>
/// Metrikker for indekseringen. Eksponeres på /metrics og hentes af Prometheus.
/// Navnene i Prometheus: mails_indexed_total, mails_skipped_total, mails_failed_total,
/// index_duration_seconds, delivery_lag_seconds.
/// </summary>
public class WorkerMetrics
{
    public const string MeterName = "SearchEngine.IndexWorker";

    private readonly Counter<long> _indexed;
    private readonly Counter<long> _skipped;
    private readonly Counter<long> _failed;
    private readonly Histogram<double> _duration;
    private readonly Histogram<double> _lag;
    private readonly KeyValuePair<string, object?> _worker;

    public WorkerMetrics(IMeterFactory meterFactory, WorkerInfo info)
    {
        var meter = meterFactory.Create(MeterName);
        _worker = new("worker", info.Name);

        // K2: mails pr. sekund = rate(mails_indexed_total) - pr. worker og pr. shard
        _indexed = meter.CreateCounter<long>("mails_indexed", "{mail}", "Mails indekseret af denne worker");
        _skipped = meter.CreateCounter<long>("mails_skipped", "{mail}", "Mails sprunget over, fordi de allerede var indekseret");
        // K3: fejl, både genforsøg (final=false) og endelige fejl (final=true)
        _failed = meter.CreateCounter<long>("mails_failed", "{mail}", "Mislykkede forsøg på at indeksere en mail");
        _duration = meter.CreateHistogram<double>("index_duration", "s", "Tid til at indeksere én mail");
        // K1: tid fra mailen blev afleveret, til den blev søgbar
        _lag = meter.CreateHistogram<double>("delivery_lag", "s", "Tid fra aflevering til søgbar");
    }

    public void Indexed(IndexResult result, TimeSpan duration)
    {
        var shard = new KeyValuePair<string, object?>("shard", result.Shard);
        if (result.IsNew)
        {
            _indexed.Add(1, _worker, shard);
            _lag.Record(result.LagSeconds, _worker);
        }
        else
        {
            _skipped.Add(1, _worker, shard);
        }
        _duration.Record(duration.TotalSeconds, _worker);
    }

    public void Failed(bool final) => _failed.Add(1, _worker, new("final", final ? "true" : "false"));
}

/// <summary>Navnet på denne worker (fx "w1") - bruges i logs og metrikker.</summary>
public record WorkerInfo(string Name);
