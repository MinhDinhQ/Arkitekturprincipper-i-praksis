namespace LoadBalancer
{
    /// <summary>
    /// Skeduleringsstrategi: vælger hvilken (rask) instans næste forespørgsel skal til.
    /// Nye strategier tilføjes ved at implementere interfacet og registrere den i
    /// StrategyFactory.
    /// </summary>
    public interface ILoadBalancerStrategy
    {
        string Name { get; }

        ServiceInstance? Next(IReadOnlyList<ServiceInstance> healthy);
    }

    /// <summary>Skiftevis til hver instans.</summary>
    public class RoundRobinStrategy : ILoadBalancerStrategy
    {
        private int _counter = -1;

        public string Name => "roundrobin";

        public ServiceInstance? Next(IReadOnlyList<ServiceInstance> healthy)
        {
            if (healthy.Count == 0) return null;
            var i = (int)((uint)Interlocked.Increment(ref _counter) % (uint)healthy.Count);
            return healthy[i];
        }
    }

    /// <summary>Tilfældig instans - simpel og uden delt tilstand.</summary>
    public class RandomStrategy : ILoadBalancerStrategy
    {
        public string Name => "random";

        public ServiceInstance? Next(IReadOnlyList<ServiceInstance> healthy) =>
            healthy.Count == 0 ? null : healthy[Random.Shared.Next(healthy.Count)];
    }

    /// <summary>
    /// Den instans der har færrest igangværende forespørgsler. Tager højde for at
    /// nogle søgninger er langt dyrere end andre.
    /// </summary>
    public class LeastConnectionsStrategy : ILoadBalancerStrategy
    {
        public string Name => "leastconnections";

        public ServiceInstance? Next(IReadOnlyList<ServiceInstance> healthy) =>
            healthy.OrderBy(s => s.ActiveConnections).ThenBy(s => s.TotalRequests).FirstOrDefault();
    }

    public static class StrategyFactory
    {
        public static readonly string[] Names = { "roundrobin", "random", "leastconnections" };

        public static ILoadBalancerStrategy? Create(string name) => name.ToLowerInvariant() switch
        {
            "roundrobin" => new RoundRobinStrategy(),
            "random" => new RandomStrategy(),
            "leastconnections" => new LeastConnectionsStrategy(),
            _ => null
        };
    }
}
