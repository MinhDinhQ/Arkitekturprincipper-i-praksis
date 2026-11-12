using Shared;
using Shared.Proxy;
using WebSearch.Components;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Web-appen bruger samme proxy som ConsoleSearch. SearchApiUrl peger normalt på
// LoadBalanceren - web-appen ved ikke om der er én eller flere SearchAPI'er bag.
var searchApiUrl = builder.Configuration["SearchApiUrl"] ?? "http://localhost:5100/";
builder.Services.AddHttpClient("search", c => c.BaseAddress = new Uri(searchApiUrl));
builder.Services.AddScoped<ISearchLogic>(sp =>
    new SearchApiProxy(sp.GetRequiredService<IHttpClientFactory>().CreateClient("search")));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
