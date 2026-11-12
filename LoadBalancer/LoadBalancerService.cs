namespace LoadBalancer
{
    /// <summary>
    /// Kernen i loadbalanceren: vælger instans via den aktuelle strategi og
    /// videresender forespørgslen. Fejler en instans, markeres den som syg og
    /// forespørgslen prøves på en anden (failover).
    /// </summary>
    public class LoadBalancerService
    {
        private const int MaxAttempts = 3;

        private readonly ServiceRegistry _registry;
        private readonly HttpClient _http;
        private readonly ILogger<LoadBalancerService> _logger;
        private ILoadBalancerStrategy _strategy;

        public LoadBalancerService(ServiceRegistry registry, ILoadBalancerStrategy strategy,
            IHttpClientFactory httpClientFactory, ILogger<LoadBalancerService> logger)
        {
            _registry = registry;
            _strategy = strategy;
            _http = httpClientFactory.CreateClient("backend");
            _logger = logger;
        }

        public ILoadBalancerStrategy Strategy
        {
            get => Volatile.Read(ref _strategy);
            set => Volatile.Write(ref _strategy, value);
        }

        public async Task ForwardAsync(HttpContext context)
        {
            var request = context.Request;
            var pathAndQuery = request.Path + request.QueryString;
            var tried = new HashSet<ServiceInstance>();

            // Body læses én gang, så den kan sendes igen ved failover.
            byte[]? body = null;
            if (request.ContentLength > 0 || request.Headers.TransferEncoding.Count > 0)
            {
                using var ms = new MemoryStream();
                await request.Body.CopyToAsync(ms, context.RequestAborted);
                body = ms.ToArray();
            }

            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                // Er alle markeret syge, er markeringen måske forældet (fx hvis loadbalanceren
                // startede før instanserne) - så prøves alle frem for at afvise med det samme.
                var pool = _registry.Healthy;
                if (pool.Count == 0) pool = _registry.All;
                var candidates = pool.Where(s => !tried.Contains(s)).ToList();
                var strategy = Strategy;
                var target = strategy.Next(candidates);
                if (target == null) break;
                tried.Add(target);

                using var message = new HttpRequestMessage(new HttpMethod(request.Method), target.Url + pathAndQuery);
                if (body != null)
                {
                    message.Content = new ByteArrayContent(body);
                    if (request.ContentType != null)
                        message.Content.Headers.TryAddWithoutValidation("Content-Type", request.ContentType);
                }

                target.RequestStarted();
                try
                {
                    using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
                    target.Healthy = true;
                    target.LastError = null;

                    context.Response.StatusCode = (int)response.StatusCode;
                    foreach (var h in response.Content.Headers)
                        context.Response.Headers[h.Key] = h.Value.ToArray();
                    foreach (var h in response.Headers.Where(h => h.Key != "Transfer-Encoding"))
                        context.Response.Headers[h.Key] = h.Value.ToArray();

                    // Gør det synligt hvem der svarede og hvorfor
                    context.Response.Headers["X-LoadBalancer-Backend"] = target.Url;
                    context.Response.Headers["X-LoadBalancer-Strategy"] = strategy.Name;

                    await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
                    _logger.LogInformation("{Method} {Path} -> {Backend} ({Strategy}) {Status}",
                        request.Method, pathAndQuery, target.Url, strategy.Name, (int)response.StatusCode);
                    return;
                }
                catch (HttpRequestException e)
                {
                    // Instansen svarer ikke - tag den ud af rotation indtil health check siger den er rask igen.
                    target.RequestFailed();
                    target.Healthy = false;
                    target.LastError = e.Message;
                    _logger.LogWarning("Backend {Backend} failed: {Error} - trying another instance", target.Url, e.Message);
                }
                finally
                {
                    target.RequestEnded();
                }
            }

            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsync("Ingen rask SearchAPI-instans til rådighed");
        }
    }
}
