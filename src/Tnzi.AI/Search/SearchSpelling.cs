namespace Tnzi.AI.Search;

/// <summary>A word of the search vocabulary offered as a correction.</summary>
/// <param name="Term">The vocabulary word.</param>
/// <param name="DocumentCount">How many stored texts contain it.</param>
public sealed record SearchSpellingCandidate(string Term, int DocumentCount);

/// <summary>A correction that was applied to a query.</summary>
/// <param name="From">The word as typed.</param>
/// <param name="To">The word searched instead.</param>
/// <param name="Similarity">How close they are, 0 to 1 (see <see cref="SearchSpelling.Similarity"/>).</param>
public sealed record SearchSpellingCorrection(string From, string To, double Similarity);

/// <summary>
/// Spelling correction for search: when a word finds nothing, the closest word of the search vocabulary (the words
/// the stored texts actually contain) is tried instead, if it is close enough and common enough.
/// </summary>
/// <remarks>
/// <para>
/// Closeness is <c>1 - d / max(len)</c> with <c>d</c> the optimal string alignment distance (Levenshtein plus adjacent
/// transpositions), so one swapped pair in a six-letter word (<c>cofnig</c> → <c>config</c>) scores 0.83. Trigram
/// similarity is only used to fetch candidates (it scores transpositions poorly: 0.27 for that pair).
/// </para>
/// <para>
/// The vocabulary is shared by everyone whose texts are indexed, so a correction must never reveal a word from
/// someone else's texts: callers adopt a correction only when the corrected query has results the user may see.
/// </para>
/// </remarks>
public static class SearchSpelling
{
    /// <summary>Shortest word corrected.</summary>
    public const int MinWordLength = 4;

    /// <summary>Longest word corrected.</summary>
    public const int MaxWordLength = 40;

    /// <summary>Default lowest similarity adopted.</summary>
    public const double DefaultMinSimilarity = 0.8;

    /// <summary>Default fewest stored texts a correction must appear in.</summary>
    public const int DefaultMinDocumentCount = 2;

    /// <summary>Whether <paramref name="word"/> is eligible for correction (a plain Latin word of 4 to 40 letters).</summary>
    public static bool IsCorrectable(string word)
        => word.Length is >= MinWordLength and <= MaxWordLength && word.All(char.IsAsciiLetter);

    /// <summary>
    /// The best of <paramref name="candidates"/> for <paramref name="word"/>: similarity at least
    /// <paramref name="minSimilarity"/>, in at least <paramref name="minDocumentCount"/> texts, not the word itself;
    /// highest similarity first, then most common, then alphabetical. Null when none qualifies.
    /// </summary>
    public static SearchSpellingCorrection? Choose(
        string word,
        IEnumerable<SearchSpellingCandidate> candidates,
        double minSimilarity = DefaultMinSimilarity,
        int minDocumentCount = DefaultMinDocumentCount)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var lower = word.ToLowerInvariant();
        return candidates
            .Where(c => c.DocumentCount >= minDocumentCount && !string.Equals(c.Term, lower, StringComparison.Ordinal))
            .Select(c => (c, sim: Similarity(lower, c.Term)))
            .Where(x => x.sim >= minSimilarity)
            .OrderByDescending(x => x.sim)
            .ThenByDescending(x => x.c.DocumentCount)
            .ThenBy(x => x.c.Term, StringComparer.Ordinal)
            .Select(x => new SearchSpellingCorrection(word, x.c.Term, Math.Round(x.sim, 4)))
            .FirstOrDefault();
    }

    /// <summary><c>1 - OSA distance / longer length</c>, case-insensitive; 1 for equal words, 0 when either is empty.</summary>
    public static double Similarity(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        var distance = OptimalStringAlignmentDistance(a.ToLowerInvariant(), b.ToLowerInvariant());
        return 1.0 - (double)distance / Math.Max(a.Length, b.Length);
    }

    /// <summary>Levenshtein distance that also counts swapping two adjacent characters as one edit.</summary>
    public static int OptimalStringAlignmentDistance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }

        return d[a.Length, b.Length];
    }
}
