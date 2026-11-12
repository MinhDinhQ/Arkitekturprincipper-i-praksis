namespace SearchAPI
{
    /// <summary>
    /// Identificerer denne instans af SearchAPI, så man kan se hvilken instans
    /// LoadBalanceren har sendt en forespørgsel til. I Kubernetes er
    /// MachineName = pod-navnet.
    /// </summary>
    public class InstanceInfo
    {
        public InstanceInfo(IConfiguration config)
        {
            Id = config["INSTANCE_ID"] ?? $"{Environment.MachineName}:{Environment.ProcessId}";
            Version = typeof(InstanceInfo).Assembly.GetName().Version?.ToString() ?? "1.0.0";
            Started = DateTime.Now;
        }

        public string Id { get; }
        public string Version { get; }
        public DateTime Started { get; }
    }
}
