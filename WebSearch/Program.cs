using ConsoleSearch;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Før-systemet er en monolit: web-appen bruger søgelogikken og databasen direkte
// (samme klasser som ConsoleSearch). Én forbindelse pr. bruger-session (circuit),
// da DatabaseSqlite ikke er trådsikker.
builder.Services.AddScoped<IDatabase, DatabaseSqlite>();
builder.Services.AddScoped<SearchLogic>();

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
