namespace Tnzi.AI.Search;

/// <summary>
/// Chinese, Japanese and Korean text as overlapping character pairs (bigrams), the usual way to index languages
/// written without spaces: <c>数据库迁移</c> → <c>数据 据库 库迁 迁移</c>.
/// </summary>
/// <remarks>
/// <para>
/// PostgreSQL's <c>simple</c> configuration keeps a whole run of CJK characters as one word, so a two-character word
/// inside a sentence cannot be found through the vector, and trigram indexes cannot serve a two-character substring
/// either (it holds no trigram). Writers therefore store the bigrams of a text next to it and index them in the same
/// vector: a two-character query is one indexed word, a longer one a phrase of consecutive bigrams (which matches
/// exactly where the characters are consecutive), and a single character a prefix of a bigram or a run's last character.
/// </para>
/// <para>
/// Each run (characters between non-CJK characters or punctuation) is split on its own, so a phrase never spans two runs.
/// </para>
/// </remarks>
public static class SearchCjk
{
    /// <summary>Default cap on the returned text, in characters.</summary>
    public const int DefaultMaxLength = 30_000;

    /// <summary>
    /// The bigrams of every CJK run in <paramref name="text"/>, space separated, in text order, followed for each run
    /// by its last character on its own (so a single-character search finds a character that ends a run). A run of one
    /// character is that character. Empty when the text has no CJK characters.
    /// </summary>
    public static string Extract(string? text, int maxLength = DefaultMaxLength)
    {
        if (string.IsNullOrEmpty(text) || maxLength <= 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var cjk = i < text.Length && SearchQueryPlanner.IsCjk(text[i]);
            if (cjk)
            {
                if (start < 0)
                {
                    start = i;
                }

                continue;
            }

            if (start < 0)
            {
                continue;
            }

            if (!AppendRun(builder, text.AsSpan(start, i - start), maxLength))
            {
                break;
            }

            start = -1;
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// The query form of a CJK term: its bigrams in order (match them as a phrase), or for a single character that
    /// character (match it as a prefix, or exactly).
    /// </summary>
    public static IReadOnlyList<string> QueryBigrams(string term)
    {
        if (string.IsNullOrEmpty(term))
        {
            return [];
        }

        if (term.Length == 1)
        {
            return [term];
        }

        var result = new List<string>(term.Length - 1);
        for (var i = 0; i + 1 < term.Length; i++)
        {
            result.Add(term.Substring(i, 2));
        }

        return result;
    }

    private static bool AppendRun(StringBuilder builder, ReadOnlySpan<char> run, int maxLength)
    {
        var needed = run.Length == 1 ? 2 : (run.Length - 1) * 3 + 2;
        if (builder.Length + needed > maxLength)
        {
            return false;
        }

        if (run.Length == 1)
        {
            builder.Append(run[0]).Append(' ');
            return true;
        }

        for (var i = 0; i + 1 < run.Length; i++)
        {
            builder.Append(run[i]).Append(run[i + 1]).Append(' ');
        }

        // The last character alone. Query phrases are made of bigrams only, so this token never completes one
        builder.Append(run[^1]).Append(' ');
        return true;
    }
}
