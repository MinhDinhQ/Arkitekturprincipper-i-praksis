using System.Collections.Concurrent;
using Indexing;

namespace WebSearch.Services;

/// <summary>
/// De fire udleveringer i testsagen (samme som scripts/maaling/deliver.sh og k8s/aflever.sh)
/// og hvor mailene ligger:
///  - Kubernetes:      /data/sag/medium (hostPath på noden)
///  - docker-compose:  MAIL_ROOT sættes til &lt;repo&gt;/Data/sag/medium
///  - dotnet run:      &lt;repo&gt;/Data/sag/medium
/// </summary>
public class Udleveringer
{
    public record Definition(int Nr, string Name, string Description, string[] Persons);

    public static readonly Definition[] All =
    [
        new(1, "Udlevering 1", "Sagens første mails", ["allen-p", "arnold-j"]),
        new(2, "Udlevering 2", "Den store udlevering lige før fristen", ["beck-s"]),
        new(3, "Udlevering 3", "En almindelig ny portion", ["bass-e", "arora-h", "badeer-r"]),
        new(4, "Udlevering 4", "Sagen bliver stor", ["bailey-s", "baughman-d", "benson-r", "blair-l",
            "brawner-s", "buy-r", "campbell-l", "carson-m", "cash-m"]),
    ];

    private readonly ConcurrentDictionary<int, int> _mailCounts = new();

    public Udleveringer(IConfiguration config)
    {
        MailRoot = config["MAIL_ROOT"] is { Length: > 0 } root ? root
            : Directory.Exists("/data/sag/medium") ? "/data/sag/medium"
            : Path.Combine(RepoRoot(), "Data", "sag", "medium");
    }

    public string MailRoot { get; }

    public bool MailsAvailable => Directory.Exists(MailRoot);

    public string[] Folders(Definition d) => d.Persons.Select(p => Path.Combine(MailRoot, p)).ToArray();

    /// <summary>Antal mails i udleveringen (tælles én gang).</summary>
    public int CountMails(Definition d) =>
        _mailCounts.GetOrAdd(d.Nr, _ => DeliveryPublisher.FindMails(Folders(d)).Count);

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "SearchSystem.sln")))
                return dir.FullName;
        return Directory.GetCurrentDirectory();
    }
}
