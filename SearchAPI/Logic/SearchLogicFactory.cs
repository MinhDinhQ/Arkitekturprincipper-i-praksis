using SearchAPI.Data;
using Shared;

namespace SearchAPI.Logic
{
    /// <summary>
    /// Bygger søgelogikken ud fra konfigurationen. Én database giver en
    /// almindelig SearchLogic; flere databaser giver en ShardedSearchLogic.
    /// Resten af API'et kender kun ISearchLogic.
    /// </summary>
    public static class SearchLogicFactory
    {
        public static ISearchLogic Create(IReadOnlyList<DatabaseOptions> databases)
        {
            // Ufuldstændige entries (fx fra miljøvariabler) springes over
            var configured = databases.Where(d => !string.IsNullOrWhiteSpace(d.Connection)).ToList();
            if (configured.Count == 0)
                throw new InvalidOperationException("Der er ikke konfigureret nogen databaser (se 'Databases' i appsettings.json)");

            var shards = configured
                .Select(DatabaseFactory.Create)
                .Select(db => (ISearchLogic)new SearchLogic(db))
                .ToList();

            return shards.Count == 1 ? shards[0] : new ShardedSearchLogic(shards);
        }
    }
}
