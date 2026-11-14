using System;
using System.IO;

namespace Shared
{
    public class Paths
    {
        // <repo>/Data/searchDBmedium.db - kan overskrives med miljøvariablen SQLITE_DATABASE
        public static readonly string SQLITE_DATABASE =
            Environment.GetEnvironmentVariable("SQLITE_DATABASE")
            ?? Path.Combine(DataFolder(), "searchDBmedium.db");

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
