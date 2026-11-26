using RabbitMQ.Client;

namespace Indexing;

public record DeliveryResult(string Name, int Found, int New);

/// <param name="Waiting">mails i køen, der venter på en worker</param>
/// <param name="Consumers">antal workers, der lytter på køen</param>
/// <param name="Failed">mails i fejl-køen</param>
public record QueueInfo(uint Waiting, uint Consumers, uint Failed);

/// <param name="Resent">mails, der er sendt til køen igen</param>
/// <param name="Skipped">hvorfor der ikke blev genoptaget (null = der blev kigget)</param>
public record ResumeResult(int Resent, string? Skipped);

/// <summary>
/// Aflevering af mails: registrér dem i statuslisten og læg de NYE i køen.
/// Bruges både af Intake (kommandolinje) og af websidens side "Udleveringer".
/// </summary>
public sealed class DeliveryPublisher(CatalogStore catalog, IReadOnlyList<Shard>? shards = null) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;

    /// <summary>Alle mails (.txt) i mapperne - uden macOS' skjulte "._"-filer.</summary>
    public static List<string> FindMails(IEnumerable<string> folders) => folders
        .Where(Directory.Exists)
        .SelectMany(dir => Directory.EnumerateFiles(dir, "*.txt", SearchOption.AllDirectories))
        .Where(f => !Path.GetFileName(f).StartsWith("._"))
        .Select(Path.GetFullPath)
        .ToList();

    /// <summary>
    /// 1. Registrerer mailene som "afleveret" FØRST (crasher noget herefter, kan de sendes igen med --genoptag).
    /// 2. Lægger kun de nye i køen - i tilfældig rækkefølge, så de fordeles på alle shards (ingen hotspot).
    /// </summary>
    public async Task<DeliveryResult> DeliverAsync(string name, IReadOnlyList<string> folders)
    {
        var files = FindMails(folders);
        var newFiles = catalog.RegisterDelivered(files, name).ToArray();
        Random.Shared.Shuffle(newFiles);
        await PublishAsync(newFiles);
        return new DeliveryResult(name, files.Count, newFiles.Length);
    }

    /// <summary>Lægger mails i køen og venter på RabbitMQ's bekræftelse (publisher confirms).</summary>
    public async Task PublishAsync(IReadOnlyList<string> paths)
    {
        await using var channel = await OpenChannelAsync(confirms: true);
        var props = new BasicProperties { Persistent = true, ContentType = "application/json" };
        foreach (var batch in paths.Chunk(500))
        {
            await Task.WhenAll(batch.Select(p => channel.BasicPublishAsync("", Settings.IndexQueue, mandatory: true,
                basicProperties: props, body: new IndexFileMessage(p).ToBytes()).AsTask()));
        }
    }

    /// <summary>
    /// Automatisk genoptagelse (K3): finder mails, der sidder fast i "afleveret", og lægger dem i køen igen.
    ///
    /// Kataloget er sandheden, køen er kun transport. Mistes beskeder i køen (fx når RabbitMQ genstarter
    /// uden lager), står mailene stadig som "afleveret" i kataloget - og sendes igen herfra.
    ///
    /// For ikke at sende mails, der bare venter helt normalt, genoptages der kun, når
    ///  - køen er tom (ellers er mailene sandsynligvis stadig på vej), og
    ///  - mailen har ventet mindst <paramref name="minAge"/>.
    /// Sendes en mail alligevel to gange, sker der ikke noget: indekseringen er idempotent.
    /// "fejlet" genoptages IKKE - de har fejlet 3 gange og skal undersøges af et menneske (fejl-køen).
    /// </summary>
    public async Task<ResumeResult> ResumeStuckAsync(TimeSpan minAge)
    {
        var queue = await GetQueueInfoAsync();
        if (queue.Waiting > 0)
            return new ResumeResult(0, $"køen har stadig {queue.Waiting:N0} beskeder - venter");

        var stuck = catalog.PendingPaths(minAge);
        if (stuck.Count > 0) await PublishAsync(stuck);
        return new ResumeResult(stuck.Count, null);
    }

    public async Task<QueueInfo> GetQueueInfoAsync()
    {
        await using var channel = await OpenChannelAsync(confirms: false);
        var index = await channel.QueueDeclarePassiveAsync(Settings.IndexQueue);
        var failed = await channel.QueueDeclarePassiveAsync(Queue.FailedQueue);
        return new QueueInfo(index.MessageCount, index.ConsumerCount, failed.MessageCount);
    }

    /// <summary>
    /// Sletter én udlevering: dens mails fjernes fra søgeindekset (alle shards) og fra statuslisten.
    /// Må ikke kaldes, mens udleveringen indekseres - så ville workerne lægge mailene tilbage.
    /// </summary>
    public int DeleteDelivery(string name)
    {
        var paths = catalog.PathsInDelivery(name);
        foreach (var shard in shards ?? Settings.Shards)
        {
            using var store = new ShardStore(shard);
            foreach (var batch in paths.Chunk(5000)) store.DeleteDocuments(batch);
        }
        catalog.DeleteDelivery(name);
        return paths.Count;
    }

    /// <summary>Nulstiller hele sagen: køer, statusliste, shard-kort og alle shards.</summary>
    public async Task ResetAllAsync()
    {
        await PurgeAsync();
        catalog.Reset();
        foreach (var shard in shards ?? Settings.Shards)
        {
            using var store = new ShardStore(shard);
            store.Reset();
        }
    }

    /// <summary>Tømmer køerne - kun til målinger og demo.</summary>
    public async Task<uint> PurgeAsync()
    {
        await using var channel = await OpenChannelAsync(confirms: false);
        return await channel.QueuePurgeAsync(Settings.IndexQueue) + await channel.QueuePurgeAsync(Queue.FailedQueue);
    }

    // Én forbindelse til RabbitMQ deles; hver handling får sin egen kanal
    private async Task<IChannel> OpenChannelAsync(bool confirms)
    {
        await _lock.WaitAsync();
        try
        {
            if (_connection is not { IsOpen: true })
            {
                if (_connection is not null) await _connection.DisposeAsync();
                _connection = await Queue.ConnectAsync("aflevering");
            }
        }
        finally { _lock.Release(); }

        var channel = await _connection.CreateChannelAsync(confirms
            ? new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true)
            : null);
        await Queue.DeclareAsync(channel);
        return channel;
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
