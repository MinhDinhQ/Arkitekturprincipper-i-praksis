using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Shared;

namespace Indexer
{
    public class App
    {
        /// <summary>
        /// Uden argumenter: spørger efter databasetype og indekserer Config.FOLDER
        /// til Paths.SQLITE_DATABASE / Paths.POSTGRES_DATABASE (som før).
        ///
        /// Med argumenter: indexer &lt;sqlite-fil&gt; &lt;folder&gt; [folder ...]
        /// Indekserer de angivne foldere til den angivne SQLite-fil. Bruges til
        /// at lave flere databaser med forskellige dokumenter (opgave 6.1).
        /// </summary>
        public void Run(string[] args)
        {
            IDatabase db;
            List<DirectoryInfo> roots;

            if (args.Length >= 2)
            {
                db = new DatabaseSqlite(args[0]);
                roots = args.Skip(1).Select(f => new DirectoryInfo(f)).ToList();
                Console.WriteLine($"Indexing into {Path.GetFullPath(args[0])}");
            }
            else
            {
                db = GetDatabase();
                roots = new List<DirectoryInfo> { new DirectoryInfo(Config.FOLDER) };
            }

            Crawler crawler = new Crawler(db);

            DateTime start = DateTime.Now;

            foreach (var root in roots)
                crawler.IndexFilesIn(root, new List<string> { ".txt"});

            TimeSpan used = DateTime.Now - start;
            Console.WriteLine("DONE! used " + used.TotalMilliseconds);

            var all = db.GetAllWords();

            Console.WriteLine($"Indexed {db.DocumentCounts} documents");
            Console.WriteLine($"Number of different words: {all.Count}");
            int count = 10;
            Console.WriteLine($"The first {count} is:");
            foreach (var p in all) {
                Console.WriteLine("<" + p.Key + ", " + p.Value + ">");
                count--;
                if (count == 0) break;
            }
        }

        private IDatabase GetDatabase()
        {
            Console.Write("Use SQLite (1) or Postgres (2) database?");
            string input = Console.ReadLine();
            if (input.Equals("1"))
                return new DatabaseSqlite();
            else if (input.Equals("2"))
                return new DatabasePostgres();
            Console.WriteLine("Wrong input - try again...");
            return GetDatabase();
        }
    }
}
