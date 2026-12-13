namespace Tnzi.AI.Search;

/// <summary>How the clauses of a <see cref="SearchQueryPlan"/> combine.</summary>
public enum SearchQueryKind
{
    /// <summary>Nothing to search for (blank, or only punctuation).</summary>
    Empty = 0,

    /// <summary>
    /// Natural words: stop words dropped, any clause may match (OR). Ranking puts the texts that match more of them,
    /// and closer together, first.
    /// </summary>
    AnyTerms = 1,

    /// <summary>
    /// Something copied from code or a log: a quoted phrase, an identifier, a path, a file extension, an issue number
    /// (<c>#123</c>) or an error word. Stop words are kept and every clause must match (AND); a quoted phrase matches
    /// as a phrase.
    /// </summary>
    Literal = 2
}

/// <summary>
/// One unit of a search: a word, an identifier, a quoted phrase, or a run of CJK characters.
/// </summary>
/// <param name="Text">The text as typed (without quotes).</param>
/// <param name="IsPhrase">Typed in quotes: its words must follow each other.</param>
/// <param name="IsCjk">
/// Chinese, Japanese or Korean characters only. A <c>simple</c> text-search configuration does not split these into
/// words, so they match through stored bigrams (<see cref="SearchCjk"/>) or as substrings, never as a single word.
/// </param>
/// <param name="IdentifierWords">
/// For an identifier (<c>ParseConfigAsync</c>, <c>parse_config.py</c>), the lowercase words it splits into
/// (<see cref="SearchIdentifiers.SplitToken"/>); empty otherwise. A text matches the clause when it holds the
/// identifier itself or those words in that order.
/// </param>
public sealed record SearchQueryClause(string Text, bool IsPhrase, bool IsCjk, IReadOnlyList<string> IdentifierWords)
{
    /// <summary>Whether the clause is an identifier (see <see cref="IdentifierWords"/>).</summary>
    public bool IsIdentifier => IdentifierWords.Count >= 2;

    /// <summary>
    /// Whether spelling correction may replace this clause: a single plain Latin word, not quoted, not an identifier.
    /// Length limits are the caller's (see <see cref="SearchSpelling"/>).
    /// </summary>
    public bool IsPlainWord => !IsPhrase && !IsCjk && !IsIdentifier && Text.All(char.IsAsciiLetter);
}

/// <summary>
/// A search query read into the clauses a store matches: produced by <see cref="SearchQueryPlanner.Plan(string?)"/>,
/// consumed by <see cref="PostgresTextSearch"/> (PostgreSQL) or <see cref="SearchTextMatcher"/> (anywhere else).
/// </summary>
/// <remarks>
/// The same plan drives every table that is searched the same way, so a consumer that keeps its own conversation
/// messages in a table of its own gets the same query semantics by planning once and handing the plan to the
/// SQL builder for its columns.
/// </remarks>
public sealed record SearchQueryPlan
{
    /// <summary>The query as received.</summary>
    public required string Original { get; init; }

    /// <summary>The query after normalisation (trimmed, whitespace collapsed, capped in length).</summary>
    public required string Normalized { get; init; }

    /// <summary>How the clauses combine.</summary>
    public required SearchQueryKind Kind { get; init; }

    /// <summary>What to match, in the order typed.</summary>
    public required IReadOnlyList<SearchQueryClause> Clauses { get; init; }

    /// <summary>Whether clauses beyond the term limit were dropped.</summary>
    public bool Truncated { get; init; }

    /// <summary>Whether there is nothing to search for.</summary>
    public bool IsEmpty => Kind == SearchQueryKind.Empty || Clauses.Count == 0;

    /// <summary>Whether any clause is CJK (matched through bigrams or as substrings).</summary>
    public bool HasCjk => Clauses.Any(c => c.IsCjk);

    /// <summary>Whether any clause is matched through the text-search vector.</summary>
    public bool HasVectorClauses => Clauses.Any(c => !c.IsCjk);

    /// <summary>
    /// Every word a match can be highlighted by: clause texts, identifier words and phrase words, lowercase, longest
    /// first, each once.
    /// </summary>
    public IReadOnlyList<string> HighlightTerms()
    {
        var terms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var clause in Clauses)
        {
            terms.Add(clause.Text);
            foreach (var word in clause.IdentifierWords)
            {
                terms.Add(word);
            }

            if (clause.IsPhrase)
            {
                foreach (var word in clause.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    terms.Add(word);
                }
            }
        }

        return terms.Where(t => t.Length > 0)
            .Select(t => t.ToLowerInvariant())
            .OrderByDescending(t => t.Length)
            .ThenBy(t => t, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// The same plan with plain-word clauses replaced (spelling correction). Keys are matched case-insensitively
    /// against <see cref="SearchQueryClause.Text"/>; clauses not named stay as they are.
    /// </summary>
    public SearchQueryPlan WithReplacedWords(IReadOnlyDictionary<string, string> replacements)
    {
        ArgumentNullException.ThrowIfNull(replacements);
        var lookup = new Dictionary<string, string>(replacements, StringComparer.OrdinalIgnoreCase);
        var clauses = Clauses
            .Select(c => c.IsPlainWord && lookup.TryGetValue(c.Text, out var to) ? c with { Text = to } : c)
            .ToList();
        var normalized = string.Join(' ', Normalized.Split(' ').Select(w => lookup.TryGetValue(w, out var to) ? to : w));
        return this with { Clauses = clauses, Normalized = normalized };
    }
}
