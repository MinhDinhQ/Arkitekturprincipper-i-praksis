namespace LoadBalancer
{
    /// <summary>
    /// Kalder periodisk GET {instans}/api/info på alle registrerede instanser og
    /// opdaterer om de er raske. Syge instanser tages ud af rotation og kommer
    /// automatisk med igen, når de svarer.
    /// </summary>
    public class HealthCheckService : BackgroundService
    {
        private readonly ServiceRegistry _registry;
        private readonly HttpClient _http;
        private readonly ILogger<HealthCheckService> _logger;
        private readonly TimeSpan _interval;

        public HealthCheckService(ServiceRegistry registry, IHttpClientFactory httpClientFactory,
            IConfiguration config, ILogger<HealthCheckService> logger)
        {
            _registry = registry;
            _http = httpClientFactory.CreateClient("health");
            _logger = logger;
            _interval = TimeSpan.FromSeconds(config.GetValue("LoadBalancer:HealthCheckSeconds", 5));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.WhenAll(_registry.All.Select(s => CheckAsync(s, stoppingToken)));
                try { await Task.Delay(_interval, stoppingToken); }
                catch (TaskCanceledException) { }
            }
        }

        private async Task CheckAsync(ServiceInstance service, CancellationToken ct)
        {
            bool healthy;
            string? error = null;
            try
            {
                using var response = await _http.GetAsync(service.Url + "/api/info", ct);
                healthy = response.IsSuccessStatusCode;
                if (!healthy) error = $"HTTP {(int)response.StatusCode}";
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                healthy = false;
                error = e.Message;
            }

            if (healthy != service.Healthy)
                _logger.LogWarning("Instance {Url} is now {State}", service.Url, healthy ? "HEALTHY" : "UNHEALTHY");

            service.Healthy = healthy;
            service.LastError = error;
        }
    }
}
