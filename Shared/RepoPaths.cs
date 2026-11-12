namespace Shared
{
    /// <summary>
    /// Relative stier (fx "Data/searchDBmedium.db") regnes fra repo-roden - mappen
    /// med SearchSystem.sln - så det er ligegyldigt hvilken mappe programmet startes
    /// fra (dotnet run beholder den aktuelle mappe). Absolutte stier (fx /data/... i
    /// Docker) bruges uændret.
    /// </summary>
    public static class RepoPaths
    {
        private static readonly Lazy<string> _root = new(FindRoot);

        public static string Root => _root.Value;

        public static string Resolve(string path) =>
            Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(Root, path));

        private static string FindRoot()
        {
            foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "SearchSystem.sln")))
                        return dir.FullName;
                }
            }
            // Ikke i repoet (fx i en container) - brug den aktuelle mappe
            return Directory.GetCurrentDirectory();
        }
    }
}
