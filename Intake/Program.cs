using System.Diagnostics;
using Indexing;

// Intake: registrerer en udlevering i statuslisten og lægger én besked pr. NY mail i køen.
// Selve indekseringen laves af IndexWorker - så mange som der er brug for.
//
// Brug:
//   Intake [--udlevering <navn>] <mappe> [mappe ...]   aflevér mails (kun nye mails sendes videre)
//   Intake --status                                    status pr. udlevering + fejlede mails (K1, K3)
//   Intake --genoptag                                  send mails, der sidder fast i "afleveret", igen
//   Intake --genoptag-auto                             det samme, men kun når køen er tom og mailen har
//                                                      ventet > 2 min (køres automatisk - se docs/UML-efter.md)
//   Intake --slet <udlevering>                         slet én udlevering fra søgeindeks og statusliste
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

// Aflevering og køen håndteres af DeliveryPublisher - samme kode som websidens side "Udleveringer"
await using var publisher = new DeliveryPublisher(store);

if (args[0] == "--reset")
{
    var purged = await publisher.PurgeAsync();
    store.Reset();
    foreach (var shard in shards) shard.Reset();
    Console.WriteLine($"Statusliste, shard-kort og {shards.Count} shards er tømt, og {purged} beskeder er fjernet fra køerne.");
    return 0;
}

if (args[0] == "--genoptag")
{
    var pending = store.PendingPaths();
    await publisher.PublishAsync(pending);
    Console.WriteLine($"{pending.Count} mails, der ikke var færdige, er sendt til køen igen.");
    return 0;
}

// Slet én udlevering fra søgeindekset og statuslisten (samme som knappen på siden Udleveringer)
if (args[0] == "--slet" && args.Length > 1)
{
    var removed = publisher.DeleteDelivery(args[1]);
    Console.WriteLine($"'{args[1]}': {removed:N0} mails er slettet fra søgeindekset og statuslisten.");
    return 0;
}

// Automatisk udgave - køres af et CronJob (Kubernetes) eller servicen "genoptager" (docker-compose)
if (args[0] == "--genoptag-auto")
{
    var minAge = TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("GENOPTAG_MIN_ALDER_S"), out var s) ? s : 120);
    var resumed = await publisher.ResumeStuckAsync(minAge);
    var now = DateTime.Now.ToString("HH:mm:ss");
    Console.WriteLine(resumed.Skipped is { } why
        ? $"{now} Genoptager ikke: {why}."
        : resumed.Resent > 0
            ? $"{now} {resumed.Resent:N0} mails sad fast i 'afleveret' i over {minAge.TotalSeconds:0} s og er sendt til køen igen."
            : $"{now} Ingen mails sidder fast.");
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

var watch = Stopwatch.StartNew();
var result = await publisher.DeliverAsync(delivery, folders);
Console.WriteLine($"'{result.Name}': {result.Found} mails fundet, {result.New} nye lagt i køen " +
                  $"({result.Found - result.New} var afleveret tidligere) på {watch.Elapsed.TotalSeconds:F1} s.");
return 0;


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
