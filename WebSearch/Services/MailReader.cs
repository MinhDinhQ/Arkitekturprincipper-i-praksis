using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace WebSearch.Services;

/// <summary>En mail læst fra disk: headere + brødtekst.</summary>
public record Mail(string Subject, string From, string To, DateTimeOffset? Date, string Folder, string Body);

/// <summary>
/// Læser mailfiler (Enron-format: headere, tom linje, brødtekst) og laver
/// uddrag med fremhævede søgeord til visning.
/// </summary>
public static class MailReader
{
    public static Mail Read(string path)
    {
        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch (IOException) { return new Mail("(kunne ikke læse filen)", "", "", null, "", ""); }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? current = null;
        int i = 0;
        for (; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0) { i++; break; }                 // tom linje = slut på headere
            if (char.IsWhiteSpace(line[0]) && current != null)    // fortsættelse af forrige header
            {
                headers[current] += " " + line.Trim();
                continue;
            }
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            current = line[..colon];
            headers[current] = line[(colon + 1)..].Trim();
        }

        string H(string key) => headers.TryGetValue(key, out var v) ? v : "";

        var from = H("X-From") is { Length: > 0 } xf ? xf : H("From");
        var to = H("X-To") is { Length: > 0 } xt ? xt : H("To");
        var folder = (H("X-Folder").Split('\\', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "").Trim('\'', ' ');

        return new Mail(
            Subject: H("Subject") is { Length: > 0 } s ? s : "(intet emne)",
            From: from,
            To: to,
            Date: ParseDate(H("Date")),
            Folder: folder,
            Body: string.Join('\n', lines.Skip(i)).Trim());
    }

    private static DateTimeOffset? ParseDate(string value)
    {
        // "Wed, 13 Dec 2000 02:17:00 -0800 (PST)" -> fjern "(PST)"
        var cleaned = Regex.Replace(value, @"\s*\(.*\)\s*$", "");
        return DateTimeOffset.TryParse(cleaned, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    /// <summary>Første linje i brødteksten der indeholder et af søgeordene (ellers starten af teksten).</summary>
    public static string Snippet(string body, IEnumerable<string> terms, int maxLength = 240)
    {
        var flat = Regex.Replace(body, @"\s+", " ").Trim();
        var pattern = TermPattern(terms);
        var match = pattern == null ? null : Regex.Match(flat, pattern, RegexOptions.IgnoreCase);

        int start = match is { Success: true } ? Math.Max(0, match.Index - 80) : 0;
        var snippet = flat.Substring(start, Math.Min(maxLength, flat.Length - start));
        return (start > 0 ? "… " : "") + snippet + (start + snippet.Length < flat.Length ? " …" : "");
    }

    /// <summary>HTML-koder teksten og fremhæver søgeordene med &lt;mark&gt;.</summary>
    public static string Highlight(string text, IEnumerable<string> terms)
    {
        var encoded = WebUtility.HtmlEncode(text);
        var pattern = TermPattern(terms.Select(t => WebUtility.HtmlEncode(t) ?? ""));
        return pattern == null ? encoded : Regex.Replace(encoded, pattern, "<mark>$0</mark>", RegexOptions.IgnoreCase);
    }

    private static string? TermPattern(IEnumerable<string> terms)
    {
        var escaped = terms.Where(t => t.Length > 0).Select(Regex.Escape).ToList();
        return escaped.Count == 0 ? null : $@"\b({string.Join('|', escaped)})\b";
    }
}
