namespace Tnzi.AI.Search;

/// <summary>
/// Splits identifiers in free text into the lowercase words they are made of, so a search for <c>parse config</c>
/// finds <c>ParseConfigAsync</c>, <c>parse_config.py</c>, <c>src/parse-config.ts</c> or <c>PARSE_CONFIG</c>.
/// </summary>
/// <remarks>
/// <para>
/// A token counts as an identifier when it joins words with <c>_ . / \ -</c> or <c>::</c>, changes case inside a word
/// (camelCase, PascalCase, <c>XMLParser</c>), or mixes letters and digits (<c>utf8</c>, <c>v2Client</c>). Plain words
/// are left out: a full-text index already holds them, and storing them twice would only skew ranking.
/// </para>
/// <para>
/// The fragments of one identifier come out next to each other (<c>parseconfigasync parse config async</c>), so a
/// phrase query over them (<c>parse &lt;-&gt; config</c>) still matches. The whole identifier, lowercased and with its
/// separators removed, comes first so that typing it run together (<c>parseconfig</c>) matches too.
/// </para>
/// <para>
/// Writers store the result next to the text (the message table's <c>SearchIdentifiers</c> column) and index it with
/// the lowest weight. Queries split their own identifiers with the same function (<see cref="SplitToken"/>).
/// </para>
/// </remarks>
public static class SearchIdentifiers
{
    /// <summary>Default cap on the returned text, in characters.</summary>
    public const int DefaultMaxLength = 8000;

    private const int MaxTokenLength = 200;
    private const int MinFragmentLength = 2;

    private static readonly char[] Separators = ['_', '.', '/', '\\', '-', ':', '#', '@', '$'];

    /// <summary>
    /// The identifier fragments in <paramref name="text"/>, space separated, lowercase, each identifier once,
    /// at most <paramref name="maxLength"/> characters. Empty when there are none.
    /// </summary>
    public static string Extract(string? text, int maxLength = DefaultMaxLength)
    {
        if (string.IsNullOrEmpty(text) || maxLength <= 0)
        {
            return string.Empty;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var builder = new StringBuilder();
        foreach (var token in Tokens(text))
        {
            var parts = SplitToken(token);
            if (parts.Count < 2)
            {
                continue;
            }

            var joined = string.Concat(parts);
            if (!seen.Add(joined))
            {
                continue;
            }

            var entry = joined + " " + string.Join(' ', parts);
            if (builder.Length + entry.Length + 1 > maxLength)
            {
                break;
            }

            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(entry);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The lowercase words one token is made of: <c>ParseConfigAsync</c> → <c>parse config async</c>,
    /// <c>parse_config.py</c> → <c>parse config py</c>, <c>HTTPServer2</c> → <c>http server 2</c>.
    /// A plain word comes back as itself (one element). Fragments shorter than two characters are dropped,
    /// except digits.
    /// </summary>
    public static IReadOnlyList<string> SplitToken(string token)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(token))
        {
            return result;
        }

        foreach (var piece in token.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            SplitCase(piece, result);
        }

        return result;
    }

    /// <summary>Whether <paramref name="token"/> is an identifier in the sense above (splits into two or more words).</summary>
    public static bool IsIdentifier(string token) => SplitToken(token).Count >= 2;

    /// <summary>Whether <paramref name="token"/> has a case change inside it (camelCase or PascalCase with a second capital).</summary>
    public static bool HasInnerCaseChange(string token)
    {
        for (var i = 1; i < token.Length; i++)
        {
            if (char.IsUpper(token[i]) && char.IsLower(token[i - 1]))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> Tokens(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var inToken = i < text.Length && IsTokenChar(text[i]);
            if (inToken && start < 0)
            {
                start = i;
            }
            else if (!inToken && start >= 0)
            {
                var length = i - start;
                if (length <= MaxTokenLength)
                {
                    yield return text.Substring(start, length).Trim(Separators);
                }

                start = -1;
            }
        }
    }

    private static bool IsTokenChar(char c) => char.IsAsciiLetterOrDigit(c) || Array.IndexOf(Separators, c) >= 0;

    private static void SplitCase(string piece, List<string> into)
    {
        var start = 0;
        for (var i = 1; i <= piece.Length; i++)
        {
            if (i < piece.Length && !IsBoundary(piece, i))
            {
                continue;
            }

            var fragment = piece[start..i].ToLowerInvariant();
            if (fragment.Length >= MinFragmentLength || (fragment.Length > 0 && char.IsAsciiDigit(fragment[0])))
            {
                into.Add(fragment);
            }

            start = i;
        }
    }

    private static bool IsBoundary(string s, int i)
    {
        var prev = s[i - 1];
        var cur = s[i];
        // aB
        if (char.IsLower(prev) && char.IsUpper(cur))
        {
            return true;
        }

        // ABc: the last capital of a run starts the next word (XMLParser → XML Parser)
        if (char.IsUpper(prev) && char.IsUpper(cur) && i + 1 < s.Length && char.IsLower(s[i + 1]))
        {
            return true;
        }

        // letter ↔ digit
        return char.IsAsciiDigit(prev) != char.IsAsciiDigit(cur);
    }
}
