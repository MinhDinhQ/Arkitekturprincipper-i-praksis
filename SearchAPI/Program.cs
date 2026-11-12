using OpenTelemetry.Metrics;
using SearchAPI;
using SearchAPI.Data;
using SearchAPI.Logic;
using Shared;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

// Søgelogikken er tilstandsløs (ud over en read-only cache af ordbogen), og
// kan derfor registreres som singleton og x-skaleres ved at starte flere instanser.
builder.Services.AddSingleton<ISearchLogic>(sp =>
{
    var databases = builder.Configuration.GetSection("Databases").Get<List<DatabaseOptions>>() ?? new();
    return SearchLogicFactory.Create(databases);
});
builder.Services.AddSingleton<InstanceInfo>();
builder.Services.AddSingleton<SearchMetrics>();

// AI (Claude): OpenTelemetry -> Prometheus (M9.03). Eksponerer /metrics.
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter(SearchMetrics.MeterName)
        .AddView("search_duration", new ExplicitBucketHistogramConfiguration
        {
            Boundaries = new double[] { 1, 5, 10, 25, 50, 100, 250, 500, 1000, 2500 }
        })
        .AddPrometheusExporter());

var app = builder.Build();

// Fejl i konfigurationen (fx manglende database) skal vise sig ved opstart - ikke ved første søgning.
app.Services.GetRequiredService<ISearchLogic>();

app.MapControllers();
app.MapPrometheusScrapingEndpoint();

app.Run();
