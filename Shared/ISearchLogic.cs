using Shared.Model;

namespace Shared
{
    /// <summary>
    /// Kontrakten for søgelogikken (step 1 i roadmap for y-skalering).
    /// Implementeres af den rigtige søgelogik i SearchAPI og af
    /// SearchApiProxy, som klienterne (ConsoleSearch og WebSearch) bruger.
    /// </summary>
    public interface ISearchLogic
    {
        /// <summary>
        /// Søg efter dokumenter som indeholder ord fra [query]. Resultatet
        /// indeholder detaljer om højst [maxAmount] dokumenter.
        /// </summary>
        Task<SearchResult> SearchAsync(string[] query, int maxAmount);
    }
}
