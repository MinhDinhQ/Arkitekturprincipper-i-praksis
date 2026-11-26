using ConsoleSearch;
using OpenTelemetry.Metrics;
using WebSearch.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Søgningen vælges med SearchMode (appsettings.json eller miljøvariabel):
//   "sqlite" - før: én SQLite-database (fuld genindeksering)
//   "shards" - efter: søgeindekset er delt op i shards pr. person (Z-skalering), der søges parallelt
// Én instans pr. bruger-session (circuit), da databaseklasserne ikke er trådsikre.
var searchMode = builder.Configuration["SearchMode"] ?? "sqlite";
// Resultat-cachen: Redis, hvis REDIS er sat (Kubernetes - fælles for alle web-pods),
// ellers i hukommelsen (docker-compose - én instans).
var redis = builder.Configuration["REDIS"];
if (!string.IsNullOrEmpty(redis))
    builder.Services.AddStackExchangeRedisCache(o => { o.Configuration = redis; o.InstanceName = "soegemaskine:"; });
else
    builder.Services.AddDistributedMemoryCache();
var cacheKind = string.IsNullOrEmpty(redis) ? "hukommelse" : "Redis";

builder.Services.AddSingleton<SearchMetrics>();

// Siden "Udleveringer": modtag mails fra websiden (samme kode som Intake). Kun i den skalerede udgave.
if (searchMode == "shards")
{
    builder.Services.AddSingleton(_ => new Indexing.CatalogStore(Indexing.Settings.Catalog));
    builder.Services.AddSingleton(sp => new Indexing.DeliveryPublisher(
        sp.GetRequiredService<Indexing.CatalogStore>(), Indexing.Settings.Shards));
    builder.Services.AddSingleton<Udleveringer>();
}
builder.Services.AddScoped<ISearchLogic>(sp =>
{
    if (searchMode != "shards")
        return new SearchLogic(new DatabaseSqlite());   // før: ingen cache

    // efter: shards (Z) + fælles ordbogs-cache (inde i søgningen) + resultat-cache (decorator)
    return new CachedSearchLogic(new ShardedSearchLogic(Indexing.Settings.Shards),
        sp.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(),
        sp.GetRequiredService<SearchMetrics>(), cacheKind,
        sp.GetRequiredService<ILogger<CachedSearchLogic>>());
});

// Metrikker til Prometheus på /metrics (søgetid = B1, cache-hit-rate)
builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics
    .AddMeter(SearchMetrics.MeterName)
    .AddView("search_duration", new ExplicitBucketHistogramConfiguration
        { Boundaries = [0.001, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5] })
    .AddPrometheusExporter());

var app = builder.Build();

// I shards-tilstand: sørg for at tabellerne findes, så søgningen virker, selv før noget er indekseret.
// Databaserne starter måske samtidig med websiden (docker compose), så der prøves igen et par gange.
if (searchMode == "shards")
{
    foreach (var shard in Indexing.Settings.Shards)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var store = new Indexing.ShardStore(shard);
                store.EnsureSchema();
                break;
            }
            catch (Exception e) when (attempt < 15)
            {
                app.Logger.LogWarning("{Shard} svarer ikke endnu ({Error}) - prøver igen", shard.Name, e.Message);
                Thread.Sleep(2000);
            }
        }
    }
    // Katalog-databasen (statusliste) skal også have sine tabeller, før siden "Udleveringer" bruges
    for (var attempt = 1; ; attempt++)
    {
        try { app.Services.GetRequiredService<Indexing.CatalogStore>().EnsureSchema(); break; }
        catch (Exception e) when (attempt < 15)
        {
            app.Logger.LogWarning("Kataloget svarer ikke endnu ({Error}) - prøver igen", e.Message);
            Thread.Sleep(2000);
        }
    }
    app.Logger.LogInformation("Søger i {Count} shards", Indexing.Settings.Shards.Count);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapPrometheusScrapingEndpoint();
app.MapGet("/health", () => Results.Ok("ok"));   // let sundhedstjek til Kubernetes
app.MapStaticAssets();
app.MapRazorComponents<WebSearch.Components.App>()
    .AddInteractiveServerRenderMode();

app.Run();
