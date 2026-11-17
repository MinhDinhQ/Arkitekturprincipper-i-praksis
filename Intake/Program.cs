using System.Diagnostics;
using Indexing;
using RabbitMQ.Client;

// Intake: registrerer en udlevering i statuslisten og lægger én besked pr. NY mail i køen.
// Selve indekseringen laves af IndexWorker - så mange som der er brug for.
//
// Brug:
//   Intake [--udlevering <navn>] <mappe> [mappe ...]   aflevér mails (kun nye mails sendes videre)
//   Intake --status                                    status pr. udlevering + fejlede mails (K1, K3)
//   Intake --genoptag                                  send mails, der sidder fast i "afleveret", igen
//   Intake --count                                     antal indekserede dokumenter
//   Intake --reset                                     tøm indeks, statusliste og køer (til målinger)

if (args.Length == 0)
{
    Console.WriteLine("Brug: Intake [--udlevering <navn>] <mappe> ... | --status | --genoptag | --count | --reset");
    return 1;
}

using var store = new CatalogStore(Settings.Catalog);
store.EnsureSchema();
var shards = Settings.Shards.Select(s => new ShardStore(s)).ToList();
foreach (var shard in shards) shard.EnsureSchema();

switch (args[0])
{
    case "--count":
        Console.WriteLine(store.IndexedCount());
        return 0;
    case "--status":
        PrintStatus(store);
        return 0;
}

await using var connection = await Queue.ConnectAsync("intake");
// Publisher confirms: RabbitMQ bekræfter hver besked, så vi ved, at den er gemt i køen
await using var channel = await connection.CreateChannelAsync(
    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
await Queue.DeclareAsync(channel);

if (args[0] == "--reset")
{
    var purged = await channel.QueuePurgeAsync(Settings.IndexQueue) + await channel.QueuePurgeAsync(Queue.FailedQueue);
    store.Reset();
    foreach (var shard in shards) shard.Reset();
    Console.WriteLine($"Statusliste, shard-kort og {shards.Count} shards er tømt, og {purged} beskeder er fjernet fra køerne.");
    return 0;
}

if (args[0] == "--genoptag")
{
    var pending = store.PendingPaths();
    await PublishAsync(channel, pending);
    Console.WriteLine($"{pending.Count} mails, der ikke var færdige, er sendt til køen igen.");
    return 0;
}

// Aflevering
var delivery = $"udlevering {DateTime.Now:yyyy-MM-dd HH:mm:ss}";
var folders = args.ToList();
var nameIndex = folders.IndexOf("--udlevering");
if (nameIndex >= 0)
{
    delivery = folders[nameIndex + 1];
    folders.RemoveRange(nameIndex, 2);
}

var files = folders
    .SelectMany(dir => Directory.EnumerateFiles(dir, "*.txt", SearchOption.AllDirectories))
    .Where(f => !Path.GetFileName(f).StartsWith("._"))   // macOS-metadata (fx fra tar), ikke mails
    .Select(Path.GetFullPath)
    .ToList();

var watch = Stopwatch.StartNew();
// 1. Registrér i statuslisten FØRST. Crasher Intake efter dette, kan --genoptag sende dem igen.
var newFiles = store.RegisterDelivered(files, delivery);
// 2. Læg de nye mails i køen - i tilfældig rækkefølge. Ellers ligger mailene person for person,
//    og alle workers skriver til samme shard på samme tid (hotspot), mens de andre shards står stille.
var shuffled = newFiles.ToArray();
Random.Shared.Shuffle(shuffled);
await PublishAsync(channel, shuffled);

Console.WriteLine($"'{delivery}': {files.Count} mails fundet, {newFiles.Count} nye lagt i køen " +
                  $"({files.Count - newFiles.Count} var afleveret tidligere) på {watch.Elapsed.TotalSeconds:F1} s.");
return 0;


static async Task PublishAsync(IChannel channel, IReadOnlyList<string> paths)
{
    var props = new BasicProperties { Persistent = true, ContentType = "application/json" };
    // Send i portioner og vent på RabbitMQ's bekræftelser for hver portion
    foreach (var batch in paths.Chunk(500))
    {
        await Task.WhenAll(batch.Select(p => channel.BasicPublishAsync("", Settings.IndexQueue, mandatory: true,
            basicProperties: props, body: new IndexFileMessage(p).ToBytes()).AsTask()));
    }
}

static void PrintStatus(CatalogStore store)
{
    var rows = store.GetStatus();
    if (rows.Count == 0)
    {
        Console.WriteLine("Ingen udleveringer endnu.");
        return;
    }

    Console.WriteLine($"{"Udlevering",-28} {"Afleveret",10} {"Indekseret",11} {"Fejlet",7} {"Venter",7}  Tid til søgbar");
    foreach (var r in rows)
    {
        var time = r.SecondsToSearchable is { } s ? $"{s:F1} s" : "(i gang)";
        Console.WriteLine($"{r.Delivery,-28} {r.Total,10:N0} {r.Indexed,11:N0} {r.Failed,7:N0} {r.Pending,7:N0}  {time}");
    }

    var total = rows.Sum(r => r.Total);
    var accounted = rows.Sum(r => r.Indexed + r.Failed);
    Console.WriteLine();
    Console.WriteLine(rows.Sum(r => r.Pending) == 0
        ? $"K3: afleveret {total:N0} = indekseret {rows.Sum(r => r.Indexed):N0} + fejlet {rows.Sum(r => r.Failed):N0}  ✓"
        : $"K3: {total - accounted:N0} mails er endnu ikke færdige");

    var shardRows = store.GetShardStatus();
    if (shardRows.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Shards (Z-skalering pr. person):");
        foreach (var r in shardRows)
            Console.WriteLine($"  {r.Shard,-9} {r.Persons,3} personer  {r.Mails,8:N0} mails");
    }

    var failed = store.GetFailed();
    if (failed.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Fejlede mails:");
        foreach (var f in failed)
            Console.WriteLine($"  {f.Path}  ({f.Attempts} forsøg: {f.Error})");
    }
}
