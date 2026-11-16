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
