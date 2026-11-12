using System.Diagnostics.Metrics;

namespace SearchAPI
{
    // AI (Claude): instrumentering til M9.03 - egne metrikker for søgemaskinen.
    // Eksponeres for Prometheus via /metrics (se Program.cs).
    public class SearchMetrics
    {
        public const string MeterName = "SearchEngine.SearchAPI";

        private readonly Counter<long> _searches;
        private readonly Counter<long> _failures;
        private readonly Histogram<double> _duration;
        private readonly Histogram<long> _hits;

        public SearchMetrics(IMeterFactory meterFactory)
        {
            var meter = meterFactory.Create(MeterName);

            // Antal søgninger - sammenlign med antal kald i load-testen.
            _searches = meter.CreateCounter<long>("search_requests", unit: "{request}",
                description: "Antal søgninger udført af denne instans");

            _failures = meter.CreateCounter<long>("search_failures", unit: "{request}",
                description: "Antal søgninger der fejlede");

            // Svartid for selve søgelogikken (database + fletning) - uden HTTP-overhead.
            _duration = meter.CreateHistogram<double>("search_duration", unit: "ms",
                description: "Tid brugt i søgelogikken");

            // Hvor mange dokumenter matcher - store resultater giver langsomme søgninger.
            _hits = meter.CreateHistogram<long>("search_hits", unit: "{document}",
                description: "Antal dokumenter der matcher søgningen");
        }

        public void Searched(TimeSpan duration, int hits)
        {
            _searches.Add(1);
            _duration.Record(duration.TotalMilliseconds);
            _hits.Record(hits);
        }

        public void Failed() => _failures.Add(1);
    }
}
