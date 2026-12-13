namespace Tnzi.AI.Search;

/// <summary>A highlighted range in a snippet.</summary>
/// <param name="Start">Offset in the snippet text (UTF-16 code units).</param>
/// <param name="Length">Length in UTF-16 code units.</param>
public sealed record SearchHighlight(int Start, int Length);

/// <summary>A short excerpt of a text around its first match, with the matched ranges.</summary>
/// <param name="Text">The excerpt, single-line, with <c>…</c> where it was cut.</param>
/// <param name="Highlights">Where the terms occur in <paramref name="Text"/>, in order, not overlapping.</param>
public sealed record SearchSnippetResult(string Text, IReadOnlyList<SearchHighlight> Highlights);

/// <summary>
/// Excerpts and occurrence counts for search results, computed on the text itself (not through the index), so they
/// mean the same on every database.
/// </summary>
public static class SearchSnippet
{
    /// <summary>Default characters kept on each side of the first match.</summary>
    public const int DefaultRadius = 80;

    /// <summary>
    /// An excerpt of <paramref name="text"/> around the earliest occurrence of any of <paramref name="terms"/>
    /// (case-insensitive), with every occurrence inside it highlighted. Without an occurrence, the beginning of the text.
    /// </summary>
    public static SearchSnippetResult Build(string? text, IReadOnlyList<string> terms, int radius = DefaultRadius)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (string.IsNullOrEmpty(text))
        {
            return new SearchSnippetResult(string.Empty, []);
        }

        var usable = terms.Where(t => !string.IsNullOrEmpty(t)).OrderByDescending(t => t.Length).ToList();
        var first = -1;
        foreach (var term in usable)
        {
            var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
            if (at >= 0 && (first < 0 || at < first))
            {
                first = at;
            }
        }

        var start = first < 0 ? 0 : Math.Max(0, first - radius);
        var end = Math.Min(text.Length, (first < 0 ? 0 : first) + radius * 2);
        start = SafeBoundary(text, start);
        end = SafeBoundary(text, end);

        var prefix = start > 0 ? "…" : string.Empty;
        var suffix = end < text.Length ? "…" : string.Empty;
        var body = Flatten(text[start..end]);
        var excerpt = prefix + body + suffix;

        var highlights = new List<SearchHighlight>();
        var taken = new bool[excerpt.Length];
        foreach (var term in usable)
        {
            var from = prefix.Length;
            while (from < prefix.Length + body.Length)
            {
                var at = excerpt.IndexOf(term, from, prefix.Length + body.Length - from, StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                {
                    break;
                }

                if (!taken.AsSpan(at, term.Length).Contains(true))
                {
                    taken.AsSpan(at, term.Length).Fill(true);
                    highlights.Add(new SearchHighlight(at, term.Length));
                }

                from = at + term.Length;
            }
        }

        return new SearchSnippetResult(excerpt, highlights.OrderBy(h => h.Start).ToList());
    }

    /// <summary>Non-overlapping, case-insensitive occurrences of <paramref name="term"/> in <paramref name="text"/>.</summary>
    public static int CountOccurrences(string? text, string term)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(term))
        {
            return 0;
        }

        var count = 0;
        var from = 0;
        while (true)
        {
            var at = text.IndexOf(term, from, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return count;
            }

            count++;
            from = at + term.Length;
        }
    }

    private static int SafeBoundary(string text, int index)
        => index > 0 && index < text.Length && char.IsLowSurrogate(text[index]) ? index - 1 : index;

    private static string Flatten(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(c is '\r' or '\n' or '\t' ? ' ' : c);
        }

        return builder.ToString();
    }
}
