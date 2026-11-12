using System.Net.Http.Json;
using Shared.Model;

namespace Shared.Proxy
{
    /// <summary>
    /// Proxy for søgelogikken (step 3 i roadmap for y-skalering). Klienten
    /// kender kun ISearchLogic - om kaldet går direkte til en SearchAPI eller
    /// via LoadBalanceren er bestemt af den base-URL proxyen får.
    /// </summary>
    public class SearchApiProxy : ISearchLogic
    {
        private readonly HttpClient _http;

        public SearchApiProxy(HttpClient http)
        {
            _http = http;
        }

        public SearchApiProxy(string baseUrl) : this(new HttpClient { BaseAddress = new Uri(baseUrl) })
        {
        }

        public async Task<SearchResult> SearchAsync(string[] query, int maxAmount)
        {
            var q = Uri.EscapeDataString(string.Join(' ', query));
            var url = $"api/search?query={q}&maxAmount={maxAmount}";

            var result = await _http.GetFromJsonAsync<SearchResult>(url);
            return result ?? throw new InvalidOperationException("Tomt svar fra SearchAPI");
        }
    }
}
