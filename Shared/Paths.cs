using System;
using System.IO;

namespace Shared
{
    public class Paths
    {
        // Lokalt: <repo>/Data/searchDBmedium.db. På hosts med read-only appfiler
        // sættes SQLITE_DATABASE til en skrivbar sti (fx /tmp/searchDBmedium.db).
        public static readonly string SQLITE_DATABASE = GetSqliteDatabase();

        private static string GetSqliteDatabase()
        {
            var configured = Environment.GetEnvironmentVariable("SQLITE_DATABASE");
            if (!string.IsNullOrWhiteSpace(configured))
            {
                var fullPath = Path.GetFullPath(configured);
                var parent = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                return fullPath;
            }

            return Path.Combine(DataFolder(), "searchDBmedium.db");
        }

        // set correct password
        public static readonly string POSTGRES_DATABASE =
            Environment.GetEnvironmentVariable("POSTGRES_DATABASE")
            ?? "Server=127.0.0.1:5432;User Id=postgres;Password=XXXX;database=searchmedium";

        // <repo>/Data - oprettes hvis den ikke findes (den er ikke i git)
        private static string DataFolder()
        {
            var folder = Path.Combine(RepoRoot(), "Data");
            Directory.CreateDirectory(folder);
            return folder;
        }

        // Mappen med SearchSystem.sln - uanset hvor programmet startes fra
        private static string RepoRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "SearchSystem.sln")))
                    return dir.FullName;
            return Directory.GetCurrentDirectory();
        }
    }
}
