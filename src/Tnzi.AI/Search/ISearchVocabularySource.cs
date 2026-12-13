namespace Tnzi.AI.Search;

/// <summary>
/// A store of texts whose words feed the search vocabulary (<see cref="SearchTerm"/>) that spelling correction picks
/// from. The framework registers one for thread messages; an application that searches a message table of its own
/// registers another (<c>services.AddScoped&lt;ISearchVocabularySource, MySource&gt;()</c>), and the maintenance pass
/// merges them (counts of the same word add up).
/// </summary>
public interface ISearchVocabularySource
{
    /// <summary>
    /// Every word of the stored texts with how many texts contain it. Words that are not eligible for correction
    /// (<see cref="SearchSpelling.IsCorrectable"/>) are dropped by the caller, so a source need not filter.
    /// </summary>
    IAsyncEnumerable<SearchSpellingCandidate> ReadAsync(CancellationToken ct);
}

/// <summary>Helpers for vocabulary sources.</summary>
public static class SearchVocabulary
{
    /// <summary>
    /// PostgreSQL: the words of the <c>tsvector</c> values <paramref name="vectorQuery"/> returns (one column), with
    /// their document counts, already limited to correctable words. Columns <c>"Term"</c> and <c>"DocumentCount"</c>,
    /// ready for <c>SqlQueryRaw&lt;SearchSpellingCandidate&gt;</c>. <paramref name="vectorQuery"/> is SQL the
    /// application writes (e.g. <c>SELECT "SearchVector" FROM "App_Message"</c>), never user input.
    /// </summary>
    public static string PostgresStatSql(string vectorQuery)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vectorQuery);
        var literal = "'" + vectorQuery.Replace("'", "''") + "'";
        return $"""
            SELECT word AS "Term", ndoc AS "DocumentCount"
            FROM ts_stat({literal})
            WHERE length(word) BETWEEN {SearchSpelling.MinWordLength} AND {SearchSpelling.MaxWordLength}
              AND word ~ '^[a-z]+$'
            """;
    }

    /// <summary>
    /// In memory: adds the correctable words of <paramref name="text"/> to <paramref name="counts"/>, once per text
    /// (document frequency), lowercase, split on anything that is not an ASCII letter and on case changes.
    /// </summary>
    public static void CountWords(string? text, IDictionary<string, int> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var letter = i < text.Length && char.IsAsciiLetter(text[i]);
            if (letter && start < 0)
            {
                start = i;
                continue;
            }

            if (letter || start < 0)
            {
                continue;
            }

            var token = text[start..i];
            start = -1;
            Add(token.ToLowerInvariant());
            foreach (var part in SearchIdentifiers.SplitToken(token))
            {
                Add(part);
            }
        }

        void Add(string word)
        {
            if (SearchSpelling.IsCorrectable(word) && seen.Add(word))
            {
                counts[word] = counts.TryGetValue(word, out var n) ? n + 1 : 1;
            }
        }
    }
}
