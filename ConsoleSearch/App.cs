using System;
using Shared;

namespace ConsoleSearch
{
    /// <summary>
    /// Brugerfladen. Kender kun ISearchLogic - om søgningen udføres af en
    /// enkelt SearchAPI eller via LoadBalanceren afgøres af factoryen.
    /// </summary>
    public class App
    {
        private readonly ISearchLogic mSearchLogic;

        public App(ISearchLogic searchLogic)
        {
            mSearchLogic = searchLogic;
        }

        public void Run()
        {
            Console.WriteLine("Console Search");

            while (true)
            {
                Console.WriteLine("enter search terms - q for quit");
                string? input = Console.ReadLine();
                if (input == null || input.Equals("q")) break;

                var query = input.Split(" ", StringSplitOptions.RemoveEmptyEntries);
                if (query.Length == 0) continue;

                Shared.Model.SearchResult result;
                try
                {
                    result = mSearchLogic.SearchAsync(query, 10).GetAwaiter().GetResult();
                }
                catch (Exception e)
                {
                    Console.WriteLine($"Søgningen fejlede: {e.Message}");
                    continue;
                }

                if (result.Ignored.Count > 0) {
                    Console.WriteLine($"Ignored: {string.Join(',', result.Ignored)}");
                }

                int idx = 1;
                foreach (var doc in result.DocumentHits) {
                    Console.WriteLine($"{idx} : {doc.Document.mUrl} -- contains {doc.NoOfHits} search terms");
                    Console.WriteLine("Index time: " + doc.Document.mIdxTime);
                    Console.WriteLine($"Missing: {ArrayAsString(doc.Missing.ToArray())}");
                    idx++;
                }
                Console.WriteLine("Documents: " + result.Hits + ". Time: " + result.TimeUsed.TotalMilliseconds);
                Console.WriteLine($"Served by: {result.ServedBy}");
            }
        }

        string ArrayAsString(string[] s) => s.Length == 0?"[]":$"[{String.Join(',', s)}]";
    }
}
