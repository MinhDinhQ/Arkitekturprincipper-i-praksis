using System;
using Shared;
using Shared.Proxy;

namespace ConsoleSearch
{
    /// <summary>
    /// Factory (step 1 i roadmap for y-skalering): det er kun her, der er
    /// kendskab til hvilken implementation af ISearchLogic der bruges.
    /// Efter step 3 er det en proxy, der kalder API'et over HTTP.
    ///
    /// URL'en tages fra (1) første kommandolinje-argument, (2) miljøvariablen
    /// SEARCH_API_URL, ellers (3) LoadBalanceren på http://localhost:5100.
    /// </summary>
    public static class SearchLogicFactory
    {
        public const string DefaultUrl = "http://localhost:5100/";

        public static ISearchLogic Create(string[] args)
        {
            var url = args.Length > 0 ? args[0]
                    : Environment.GetEnvironmentVariable("SEARCH_API_URL") ?? DefaultUrl;
            if (!url.EndsWith('/')) url += "/";

            Console.WriteLine($"Using search API at {url}");
            return new SearchApiProxy(url);
        }
    }
}
