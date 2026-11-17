using ConsoleSearch;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Søgningen vælges med SearchMode (appsettings.json eller miljøvariabel):
//   "sqlite" - før: én SQLite-database (fuld genindeksering)
//   "shards" - efter: søgeindekset er delt op i shards pr. person (Z-skalering), der søges parallelt
// Én instans pr. bruger-session (circuit), da databaseklasserne ikke er trådsikre.
var searchMode = builder.Configuration["SearchMode"] ?? "sqlite";
builder.Services.AddScoped<ISearchLogic>(_ => searchMode == "shards"
    ? new ShardedSearchLogic(Indexing.Settings.Shards)
    : new SearchLogic(new DatabaseSqlite()));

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
    app.Logger.LogInformation("Søger i {Count} shards", Indexing.Settings.Shards.Count);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<WebSearch.Components.App>()
    .AddInteractiveServerRenderMode();

app.Run();
