using System.Collections.Frozen;

namespace Tnzi.AI.Search;

/// <summary>Limits applied by <see cref="SearchQueryPlanner"/>.</summary>
public sealed record SearchQueryPlannerOptions
{
    /// <summary>The default limits.</summary>
    public static readonly SearchQueryPlannerOptions Default = new();

    /// <summary>Longest query read, in characters; the rest is ignored. Default 200.</summary>
    public int MaxQueryLength { get; init; } = 200;

    /// <summary>Most clauses kept; later ones are dropped and <see cref="SearchQueryPlan.Truncated"/> is set. Default 8.</summary>
    public int MaxClauses { get; init; } = 8;
}

/// <summary>
/// Reads a search box query into a <see cref="SearchQueryPlan"/>: what to match and how the parts combine.
/// </summary>
/// <remarks>
/// <para>
/// A query is <see cref="SearchQueryKind.Literal"/> when it looks copied from code or a log: it has quotes, an
/// identifier (camelCase, snake_case, kebab-case, <c>A.B</c>, an all-caps constant with <c>_</c>), a path, a file
/// extension, an issue number (<c>#123</c>) or an error word (<c>error</c>, <c>exception</c>, <c>TypeError</c>,
/// <c>ENOENT</c>, ...). Then stop words are kept and every part must match, a quoted part as a phrase.
/// </para>
/// <para>
/// Anything else is <see cref="SearchQueryKind.AnyTerms"/>: English stop words are dropped (unless that would leave
/// nothing) and any part may match; ranking sorts out which texts match best.
/// </para>
/// <para>
/// Runs of Chinese, Japanese or Korean characters become clauses of their own (<see cref="SearchQueryClause.IsCjk"/>),
/// split from Latin text they touch (<c>搜索config</c> → <c>搜索</c>, <c>config</c>).
/// </para>
/// </remarks>
public static class SearchQueryPlanner
{
    private static readonly FrozenSet<string> StopWords = new[]
    {
        "a", "about", "after", "all", "also", "am", "an", "and", "any", "are", "as", "at", "be", "been", "but", "by",
        "can", "could", "did", "do", "does", "for", "from", "had", "has", "have", "he", "her", "his", "how", "i", "if",
        "in", "into", "is", "it", "its", "just", "me", "my", "no", "not", "of", "on", "or", "our", "she", "so", "some",
        "than", "that", "the", "their", "them", "then", "there", "these", "they", "this", "to", "too", "us", "was", "we",
        "were", "what", "when", "where", "which", "who", "why", "will", "with", "would", "you", "your"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> ErrorWords = new[]
    {
        "error", "errors", "exception", "exceptions", "failed", "failure", "fatal", "panic", "panicked", "traceback",
        "stacktrace", "segfault", "errno", "enoent", "eacces", "eperm", "econnrefused", "etimedout", "eaddrinuse",
        "undefined", "nullreferenceexception", "nan", "denied", "refused", "crash", "crashed", "abort", "aborted",
        "warning", "warn", "deprecated"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly Regex ErrorTypeWord = new(@"^[A-Za-z]+(Error|Exception|Fault|Failure)$", RegexOptions.Compiled);
    private static readonly Regex FileExtension = new(@"\.[A-Za-z][A-Za-z0-9]{0,7}$", RegexOptions.Compiled);
    private static readonly Regex IssueNumber = new(@"^#\d+$", RegexOptions.Compiled);
    private static readonly Regex ErrorCode = new(@"^(E[A-Z0-9]{2,}|[A-Z]{2,}\d{2,}|0x[0-9A-Fa-f]+)$", RegexOptions.Compiled);

    /// <summary>Plans <paramref name="query"/> with the default limits.</summary>
    public static SearchQueryPlan Plan(string? query) => Plan(query, SearchQueryPlannerOptions.Default);

    /// <summary>Plans <paramref name="query"/>.</summary>
    public static SearchQueryPlan Plan(string? query, SearchQueryPlannerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var original = query ?? string.Empty;
        var normalized = Normalize(original, options.MaxQueryLength);
        if (normalized.Length == 0)
        {
            return Empty(original, normalized);
        }

        var raw = ReadClauses(normalized);
        if (raw.Count == 0)
        {
            return Empty(original, normalized);
        }

        var literal = raw.Any(c => c.IsPhrase || LooksLiteral(c.Text));
        var clauses = raw;
        if (!literal)
        {
            var kept = raw.Where(c => c.IsCjk || !StopWords.Contains(c.Text)).ToList();
            if (kept.Count > 0)
            {
                clauses = kept;
            }
        }

        // The same word twice adds nothing: keep the first
        clauses = clauses.DistinctBy(c => (c.Text.ToLowerInvariant(), c.IsPhrase)).ToList();
        var truncated = clauses.Count > options.MaxClauses;
        if (truncated)
        {
            clauses = clauses.Take(options.MaxClauses).ToList();
        }

        return new SearchQueryPlan
        {
            Original = original,
            Normalized = normalized,
            Kind = literal ? SearchQueryKind.Literal : SearchQueryKind.AnyTerms,
            Clauses = clauses,
            Truncated = truncated
        };
    }

    /// <summary>Whether <paramref name="c"/> is a Chinese, Japanese or Korean character (ideograph, kana or hangul).</summary>
    public static bool IsCjk(char c)
        => c is >= '㐀' and <= '䶿'      // CJK extension A
            or >= '一' and <= '鿿'       // CJK unified ideographs
            or >= '豈' and <= '﫿'       // CJK compatibility ideographs
            or >= '぀' and <= 'ヿ'       // hiragana, katakana
            or >= 'ㇰ' and <= 'ㇿ'       // katakana extensions
            or >= '가' and <= '힯'       // hangul syllables
            or >= 'ᄀ' and <= 'ᇿ';      // hangul jamo

    /// <summary>Whether <paramref name="text"/> holds any CJK character.</summary>
    public static bool ContainsCjk(string? text) => text is not null && text.Any(IsCjk);

    private static SearchQueryPlan Empty(string original, string normalized) => new()
    {
        Original = original,
        Normalized = normalized,
        Kind = SearchQueryKind.Empty,
        Clauses = []
    };

    private static string Normalize(string query, int maxLength)
    {
        var builder = new StringBuilder(Math.Min(query.Length, maxLength));
        var lastWasSpace = true;
        foreach (var c in query)
        {
            if (builder.Length >= maxLength)
            {
                break;
            }

            var ch = c switch
            {
                '“' or '”' or '「' or '」' or '＂' => '"',
                _ => c
            };
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                if (!lastWasSpace)
                {
                    builder.Append(' ');
                    lastWasSpace = true;
                }

                continue;
            }

            builder.Append(ch);
            lastWasSpace = false;
        }

        return builder.ToString().Trim();
    }

    private static List<SearchQueryClause> ReadClauses(string normalized)
    {
        var clauses = new List<SearchQueryClause>();
        var i = 0;
        while (i < normalized.Length)
        {
            if (normalized[i] == ' ')
            {
                i++;
                continue;
            }

            if (normalized[i] == '"')
            {
                // An unclosed quote runs to the end of the query
                var close = normalized.IndexOf('"', i + 1);
                var end = close < 0 ? normalized.Length : close;
                AddPhrase(clauses, normalized[(i + 1)..end].Trim());
                i = end + 1;
                continue;
            }

            var next = normalized.IndexOfAny([' ', '"'], i);
            var stop = next < 0 ? normalized.Length : next;
            AddToken(clauses, normalized[i..stop]);
            i = stop;
        }

        return clauses;
    }

    private static void AddPhrase(List<SearchQueryClause> clauses, string phrase)
    {
        if (phrase.Length == 0)
        {
            return;
        }

        if (ContainsCjk(phrase) && !phrase.Any(char.IsAsciiLetterOrDigit))
        {
            // A quoted CJK run is a substring already
            clauses.Add(new SearchQueryClause(phrase.Replace(" ", string.Empty), IsPhrase: false, IsCjk: true, []));
            return;
        }

        clauses.Add(new SearchQueryClause(phrase, IsPhrase: true, IsCjk: false, []));
    }

    private static void AddToken(List<SearchQueryClause> clauses, string token)
    {
        foreach (var (run, cjk) in SplitScripts(token))
        {
            if (cjk)
            {
                clauses.Add(new SearchQueryClause(run, IsPhrase: false, IsCjk: true, []));
                continue;
            }

            var trimmed = TrimPunctuation(run);
            if (trimmed.Length == 0 || !trimmed.Any(char.IsLetterOrDigit))
            {
                continue;
            }

            var words = SearchIdentifiers.SplitToken(trimmed);
            clauses.Add(new SearchQueryClause(trimmed, IsPhrase: false, IsCjk: false, words.Count >= 2 ? words : []));
        }
    }

    private static IEnumerable<(string Run, bool Cjk)> SplitScripts(string token)
    {
        var start = 0;
        for (var i = 1; i <= token.Length; i++)
        {
            if (i < token.Length && IsCjk(token[i]) == IsCjk(token[start]))
            {
                continue;
            }

            yield return (token[start..i], IsCjk(token[start]));
            start = i;
        }
    }

    private static string TrimPunctuation(string token)
    {
        // Keep the characters that make a token literal (#123, .env, path/), drop sentence punctuation around it
        var trimmed = token.TrimEnd(',', ';', ':', '!', '?', '(', ')', '[', ']', '{', '}', '\'', '`', '，', '。', '、', '；', '：', '！', '？');
        trimmed = trimmed.TrimStart(',', ';', ':', '!', '?', '(', ')', '[', ']', '{', '}', '\'', '`');
        return trimmed.EndsWith('.') && !trimmed[..^1].Contains('.') ? trimmed[..^1] : trimmed;
    }

    private static bool LooksLiteral(string token)
    {
        if (token.Length == 0 || ContainsCjk(token))
        {
            return false;
        }

        return IssueNumber.IsMatch(token)
            || token.Contains('/') || token.Contains('\\') || token.Contains('_') || token.Contains("::")
            || (token.Contains('.') && FileExtension.IsMatch(token))
            || (token.Contains('-') && token.Any(char.IsAsciiLetter) && SearchIdentifiers.IsIdentifier(token))
            || SearchIdentifiers.HasInnerCaseChange(token)
            || ErrorWords.Contains(token)
            || ErrorTypeWord.IsMatch(token)
            || ErrorCode.IsMatch(token);
    }
}
