using LoadBalancer;

var builder = WebApplication.CreateBuilder(args);

var initialServices = builder.Configuration.GetSection("LoadBalancer:Services").Get<string[]>() ?? Array.Empty<string>();
var strategyName = builder.Configuration["LoadBalancer:Strategy"] ?? "roundrobin";
var initialStrategy = StrategyFactory.Create(strategyName)
    ?? throw new InvalidOperationException($"Ukendt strategi '{strategyName}'");

builder.Services.AddHttpClient("backend", c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient("health", c => c.Timeout = TimeSpan.FromSeconds(2));
builder.Services.AddSingleton(new ServiceRegistry(initialServices));
builder.Services.AddSingleton(initialStrategy);
builder.Services.AddSingleton<LoadBalancerService>();
builder.Services.AddHostedService<HealthCheckService>();

var app = builder.Build();

// ---- Selve loadbalanceringen: alt under /api videresendes til en SearchAPI-instans ----
app.Map("/api/{**rest}", (HttpContext ctx, LoadBalancerService lb) => lb.ForwardAsync(ctx));

// ---- Administration og overvågning ("mulighed for at se om det virker") ----
var admin = app.MapGroup("/loadbalancer");

// Status: strategi og fordeling af forespørgsler pr. instans
admin.MapGet("/status", (ServiceRegistry registry, LoadBalancerService lb) => new
{
    strategy = lb.Strategy.Name,
    availableStrategies = StrategyFactory.Names,
    services = registry.All.Select(s => new
    {
        url = s.Url,
        healthy = s.Healthy,
        activeConnections = s.ActiveConnections,
        totalRequests = s.TotalRequests,
        failures = s.Failures,
        lastError = s.LastError
    })
});

// Skift strategi i drift: PUT /loadbalancer/strategy/random
admin.MapPut("/strategy/{name}", (string name, LoadBalancerService lb) =>
{
    var strategy = StrategyFactory.Create(name);
    if (strategy == null)
        return Results.BadRequest($"Ukendt strategi. Vælg mellem: {string.Join(", ", StrategyFactory.Names)}");
    lb.Strategy = strategy;
    return Results.Ok(new { strategy = strategy.Name });
});

// Tilføj/fjern instanser i drift: POST /loadbalancer/services  { "url": "http://localhost:5103" }
admin.MapPost("/services", (ServiceDto dto, ServiceRegistry registry) =>
    registry.Add(dto.Url) ? Results.Created("/loadbalancer/status", dto) : Results.Conflict("Instansen er allerede registreret"));

admin.MapDelete("/services", (string url, ServiceRegistry registry) =>
    registry.Remove(url) ? Results.NoContent() : Results.NotFound());

app.Run();

record ServiceDto(string Url);
