using Indexing;
using IndexWorker;
using NLog;
using NLog.Extensions.Logging;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

// IndexWorker: indekserer mails fra køen (se IndexingService) og eksponerer
//   /metrics  - metrikker til Prometheus
//   /health   - om workeren kører (til Kubernetes)
//
// Brug:  dotnet run --project IndexWorker -- w1
//        Navnet "wN" giver metrics-porten 9100+N (w1 -> 9101). Kan overskrives med METRICS_PORT.

var name = args.FirstOrDefault()
           ?? Environment.GetEnvironmentVariable("WORKER_NAME")
           // I en container (docker-compose) er proces-id'et altid 1 - brug containerens navn i stedet
           ?? (Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true"
               ? $"worker-{Environment.MachineName}"
               : $"worker-{Environment.ProcessId}");
var port = int.TryParse(Environment.GetEnvironmentVariable("METRICS_PORT"), out var p) ? p : DefaultPort(name);

// Bruges af NLog.config (labels i Loki og Loki-adressen)
GlobalDiagnosticsContext.Set("worker", name);
GlobalDiagnosticsContext.Set("lokiUrl", Environment.GetEnvironmentVariable("LOKI_URL") ?? "http://localhost:3100");

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [] });
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
builder.Logging.ClearProviders();
builder.Logging.AddNLog();

builder.Services.AddSingleton(new WorkerInfo(name));
builder.Services.AddSingleton(_ => new CatalogStore(Settings.Catalog));
builder.Services.AddSingleton(_ => new ShardSet(Settings.Shards));
builder.Services.AddSingleton<WorkerMetrics>();
builder.Services.AddHostedService<IndexingService>();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("indexworker", serviceInstanceId: name))
    .WithMetrics(metrics => metrics
        .AddMeter(WorkerMetrics.MeterName)
        .AddRuntimeInstrumentation()
        .AddView("index_duration", new ExplicitBucketHistogramConfiguration
            { Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5] })
        .AddView("delivery_lag", new ExplicitBucketHistogramConfiguration
            { Boundaries = [1, 5, 10, 30, 60, 120, 180, 240, 300, 600, 1200] })
        .AddPrometheusExporter());

var app = builder.Build();
app.MapPrometheusScrapingEndpoint();
app.MapGet("/health", () => Results.Ok(new { worker = name, status = "ok" }));

app.Logger.LogInformation("Worker {Worker} starter - metrikker på http://localhost:{Port}/metrics", name, port);
app.Run();

static int DefaultPort(string name) =>
    name.Length > 1 && name[0] == 'w' && int.TryParse(name[1..], out var n) ? 9100 + n : 9101;
