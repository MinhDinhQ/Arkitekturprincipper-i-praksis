using Indexing;

namespace IndexWorker;

/// <summary>Forbindelser til alle shards, så workeren kan skrive til den rigtige.</summary>
public class ShardSet : IDisposable
{
    private readonly Dictionary<string, ShardStore> _stores;

    public ShardSet(IReadOnlyList<Shard> shards)
    {
        Definitions = shards;
        _stores = shards.ToDictionary(s => s.Name, s => new ShardStore(s));
    }

    public IReadOnlyList<Shard> Definitions { get; }
    public IReadOnlyCollection<ShardStore> All => _stores.Values;
    public ShardStore this[string name] => _stores[name];

    public void Dispose()
    {
        foreach (var store in _stores.Values) store.Dispose();
    }
}
