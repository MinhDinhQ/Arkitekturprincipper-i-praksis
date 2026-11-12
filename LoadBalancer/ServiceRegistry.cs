namespace LoadBalancer
{
    /// <summary>
    /// En instans af den service der x-skaleres (her SearchAPI).
    /// </summary>
    public class ServiceInstance
    {
        private int _activeConnections;
        private long _totalRequests;
        private long _failures;

        public ServiceInstance(string url)
        {
            Url = url.TrimEnd('/');
        }

        public string Url { get; }
        public bool Healthy { get; set; } = true;
        public string? LastError { get; set; }

        public int ActiveConnections => Volatile.Read(ref _activeConnections);
        public long TotalRequests => Interlocked.Read(ref _totalRequests);
        public long Failures => Interlocked.Read(ref _failures);

        public void RequestStarted()
        {
            Interlocked.Increment(ref _activeConnections);
            Interlocked.Increment(ref _totalRequests);
        }

        public void RequestEnded() => Interlocked.Decrement(ref _activeConnections);

        public void RequestFailed() => Interlocked.Increment(ref _failures);
    }

    /// <summary>
    /// Trådsikkert register over de instanser loadbalanceren fordeler til.
    /// </summary>
    public class ServiceRegistry
    {
        private readonly object _lock = new();
        private List<ServiceInstance> _services = new();

        public ServiceRegistry(IEnumerable<string> initialUrls)
        {
            foreach (var url in initialUrls) Add(url);
        }

        public IReadOnlyList<ServiceInstance> All
        {
            get { lock (_lock) return _services; }
        }

        public IReadOnlyList<ServiceInstance> Healthy => All.Where(s => s.Healthy).ToList();

        public bool Add(string url)
        {
            var instance = new ServiceInstance(url);
            lock (_lock)
            {
                if (_services.Any(s => s.Url == instance.Url)) return false;
                // copy-on-write, så læsere aldrig ser en liste der ændres
                _services = new List<ServiceInstance>(_services) { instance };
                return true;
            }
        }

        public bool Remove(string url)
        {
            url = url.TrimEnd('/');
            lock (_lock)
            {
                var updated = _services.Where(s => s.Url != url).ToList();
                if (updated.Count == _services.Count) return false;
                _services = updated;
                return true;
            }
        }
    }
}
