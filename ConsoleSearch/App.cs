using System;
using Shared.Search;

namespace ConsoleSearch
{
    public class App
    {

        public void Run()
        {
            ISearchLogic mSearchLogic = GetSearchLogic();
            Console.WriteLine("Console Search");
            
            while (true)
            {
                Console.WriteLine("enter search terms - q for quit");
                string input = Console.ReadLine();
                if (input.Equals("q")) break;

                var query = input.Split(" ", StringSplitOptions.RemoveEmptyEntries);
               

                var result = mSearchLogic.Search(query, 100);

                if (result.IsPartial) {
                    Console.WriteLine($"ADVARSEL: ufuldstændigt resultat - {string.Join(", ", result.FailedShards)} svarede ikke");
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
            }
        }
        
        private ISearchLogic GetSearchLogic()
        {
            Console.Write("Use SQLite (1), Postgres (2) or shards (3) database?");
            string input = Console.ReadLine();
            if (input.Equals("1"))
                return new SearchLogic(new DatabaseSqlite());
            else if (input.Equals("2"))
                return new SearchLogic(new DatabasePostgres());
            else if (input.Equals("3"))
                return new ShardedSearchLogic(Indexing.Settings.Shards);
            Console.WriteLine("Wrong input - try again...");
            return GetSearchLogic();
        }

        string ArrayAsString(string[] s) => s.Length == 0?"[]":$"[{String.Join(',', s)}]";
    }
}
