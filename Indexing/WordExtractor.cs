namespace Indexing;

/// <summary>En mail klar til indeksering: ordene og den person (mailboks), den tilhører.</summary>
public record ParsedMail(HashSet<string> Words, string Person);

/// <summary>
/// Deler en fil op i ord - samme regler som den oprindelige Crawler, så de to
/// indexere bygger det samme indeks - og finder personen (opdelingsnøglen til shards).
/// </summary>
public static class WordExtractor
{
    private static readonly char[] Separators = " \\\n\t\"$'!,?;.:-_**+=)([]{}<>/@&%€#".ToCharArray();

    public static ParsedMail Extract(string path)
    {
        var words = new HashSet<string>();
        string? person = null;
        var inHeader = true;

        foreach (var line in File.ReadLines(path))
        {
            if (inHeader)
            {
                if (line.Length == 0) inHeader = false;
                // Enron-mails angiver mailboksens ejer: "X-Origin: Allen-P"
                else if (person is null && line.StartsWith("X-Origin:", StringComparison.OrdinalIgnoreCase))
                    person = line["X-Origin:".Length..].Trim().ToLowerInvariant();
            }

            foreach (var word in line.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                // Små bogstaver, så søgningen er uafhængig af store/små bogstaver (se ShardedSearchLogic).
                // Postgres-tekst må ikke indeholde NUL-tegn.
                words.Add(word.Replace("\0", "").ToLowerInvariant());
            }
        }
        words.Remove("");

        return new ParsedMail(words, string.IsNullOrEmpty(person) ? PersonFromPath(path) : person);
    }

    // Reserve: mailboksens mappe, fx .../allen-p/inbox/1.txt -> "allen-p"
    private static string PersonFromPath(string path)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3 ? parts[^3].ToLowerInvariant() : "ukendt";
    }
}
