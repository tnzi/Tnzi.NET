namespace Tnzi.AI.Search;

/// <summary>One text of a row, as <see cref="SearchTextMatcher"/> sees it.</summary>
/// <param name="Text">The text (may be null).</param>
/// <param name="Weight">How much a match here is worth: 1.0 user text, 0.4 assistant text, 0.2 tool output, 0.1 identifiers.</param>
/// <param name="IsIdentifiers">The text is a <see cref="SearchIdentifiers.Extract"/> result (identifier clauses match their words in it).</param>
public sealed record SearchTextField(string? Text, double Weight, bool IsIdentifiers = false);

/// <summary>
/// The same matching and ranking as <see cref="PostgresTextSearch"/>, computed in memory: the path for databases
/// without PostgreSQL's text search (SQLite in tests, SQL Server, ...), applied to the rows a coarse database filter
/// (<c>LIKE</c> on each clause) returned.
/// </summary>
/// <remarks>
/// Words match on word boundaries for Latin text (so <c>config</c> does not match inside <c>reconfigure</c>, as with the
/// vector) and as substrings for CJK text. Scores are on the same scale as the PostgreSQL ranking but not equal to it.
/// </remarks>
public static class SearchTextMatcher
{
    /// <summary>Whether the fields match <paramref name="plan"/>, and how well (0 when they do not).</summary>
    public static double Score(SearchQueryPlan plan, IReadOnlyList<SearchTextField> fields)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(fields);
        if (plan.IsEmpty)
        {
            return 0;
        }

        var total = 0.0;
        var matched = 0;
        foreach (var clause in plan.Clauses)
        {
            var clauseScore = 0.0;
            foreach (var field in fields)
            {
                var count = CountClause(clause, field);
                if (count > 0)
                {
                    clauseScore += field.Weight * (1 + Math.Log(count));
                }
            }

            if (clauseScore > 0)
            {
                matched++;
                total += clauseScore;
            }
            else if (plan.Kind == SearchQueryKind.Literal)
            {
                return 0;
            }
        }

        if (matched == 0)
        {
            return 0;
        }

        var length = fields.Where(f => !f.IsIdentifiers).Sum(f => f.Text?.Length ?? 0);
        // Normalised like ts_rank_cd with flag 1: divided by 1 + log(length in words, roughly)
        return total / plan.Clauses.Count / (1 + Math.Log(1 + length / 6.0));
    }

    /// <summary>A conversation's score from its messages, as <see cref="PostgresTextSearch.ConversationScoreSql"/>.</summary>
    public static decimal ConversationScore(double bestRank, int matchCount, int messageCount)
        => Math.Round((decimal)(bestRank * (1 + 0.15 * Math.Log(Math.Max(1, matchCount))) - 0.01 * Math.Log(1 + messageCount)), 6);

    /// <summary>How many times <paramref name="clause"/> occurs in <paramref name="field"/>.</summary>
    public static int CountClause(SearchQueryClause clause, SearchTextField field)
    {
        var text = field.Text;
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        if (clause.IsCjk)
        {
            return field.IsIdentifiers ? 0 : SearchSnippet.CountOccurrences(text, clause.Text);
        }

        var count = CountWord(text, clause.Text);
        if (clause.IsIdentifier)
        {
            count += field.IsIdentifiers
                ? CountWord(text, string.Join(' ', clause.IdentifierWords))
                : 0;
        }

        return count;
    }

    /// <summary>Case-insensitive occurrences of <paramref name="word"/> in <paramref name="text"/> that start and end on word boundaries.</summary>
    public static int CountWord(string text, string word)
    {
        if (word.Length == 0)
        {
            return 0;
        }

        var count = 0;
        var from = 0;
        while (from < text.Length)
        {
            var at = text.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                break;
            }

            var end = at + word.Length;
            var startsWord = at == 0 || !IsWordChar(text[at - 1]) || !IsWordChar(word[0]);
            var endsWord = end == text.Length || !IsWordChar(text[end]) || !IsWordChar(word[^1]);
            if (startsWord && endsWord)
            {
                count++;
            }

            from = at + 1;
        }

        return count;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) && !SearchQueryPlanner.IsCjk(c);
}
