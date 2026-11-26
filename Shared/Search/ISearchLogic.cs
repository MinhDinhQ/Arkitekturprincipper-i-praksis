namespace ConsoleSearch
{
    /// <summary>
    /// Søgning - enten i én database (SearchLogic, før) eller fordelt på shards
    /// (ShardedSearchLogic, efter Z-skaleringen). Brugerfladerne kender kun interfacet.
    /// </summary>
    public interface ISearchLogic
    {
        SearchResult Search(string[] query, int maxAmount);

        /// <summary>Kort beskrivelse til brugerfladen, fx "3 shards".</summary>
        string Description { get; }
    }
}
