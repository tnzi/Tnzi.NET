using Npgsql;
using NpgsqlTypes;

namespace Tnzi.AI.Search;

/// <summary>One text that feeds a weighted search vector (see <see cref="PostgresTextSearch.WeightedVectorSql"/>).</summary>
/// <param name="Expression">A SQL expression over the row's columns giving text or NULL (immutable: it runs in a generated column).</param>
/// <param name="Weight">The weight label: <c>A</c> (highest) to <c>D</c>.</param>
/// <param name="MaxLength">
/// Characters indexed from it. A PostgreSQL <c>tsvector</c> holds at most 1 MB, so very long texts are indexed from
/// their beginning only (substring search still sees all of it).
/// </param>
public sealed record PostgresVectorSource(string Expression, char Weight, int MaxLength = PostgresTextSearch.DefaultMaxIndexedLength);

/// <summary>A text column searched as substrings for CJK clauses (when CJK is not indexed in the vectors).</summary>
/// <param name="Expression">A SQL expression giving the text (may be NULL).</param>
/// <param name="Weight">A SQL expression giving how much a match here is worth relative to a vector match (e.g. by role).</param>
public sealed record PostgresSubstringColumn(string Expression, string Weight = "1");

/// <summary>Where a <see cref="SearchQueryPlan"/> is matched in one table.</summary>
public sealed record PostgresTextSearchTarget
{
    /// <summary>
    /// SQL expressions of the stored, GIN-indexed <c>tsvector</c> columns to match (e.g. <c>m."SearchVector"</c>).
    /// A row matches when any of them does; its rank is the sum of theirs. Keep what a scope leaves out in a vector of
    /// its own (the message table keeps tool output apart), so that leaving it out is choosing fewer vectors rather
    /// than filtering weights, which would make the database recheck every row the index returns.
    /// </summary>
    public required IReadOnlyList<string> Vectors { get; init; }

    /// <summary>
    /// Whether the vectors index CJK bigrams (<see cref="SearchCjk"/>): then CJK clauses match through them (a
    /// two-character word is one indexed word, a longer one a phrase of bigrams). Otherwise CJK clauses match as
    /// substrings of <see cref="SubstringColumns"/>.
    /// </summary>
    public bool CjkInVectors { get; init; }

    /// <summary>
    /// Text columns CJK clauses are matched in as substrings when <see cref="CjkInVectors"/> is false (fine for small
    /// sets such as one user's conversation titles; a large table wants the bigrams).
    /// </summary>
    public IReadOnlyList<PostgresSubstringColumn> SubstringColumns { get; init; } = [];
}

/// <summary>The SQL fragments matching and ranking one plan in one target, with their parameters.</summary>
/// <param name="Match">A boolean expression: the row matches the plan.</param>
/// <param name="Rank">
/// A <c>float8</c> expression: how well the row matches (higher is better; 0 when it does not). It reads the vectors
/// themselves, which is the expensive part of a search: compute it on a limited set of matching rows.
/// </param>
/// <param name="Parameters">The parameters both fragments use.</param>
public sealed record PostgresTextSearchSql(string Match, string Rank, IReadOnlyList<NpgsqlParameter> Parameters);

/// <summary>
/// PostgreSQL full-text search over tables that store a weighted <c>tsvector</c> (the <c>simple</c> configuration:
/// no stemming, no stop words, so identifiers, code and any language index the same way) next to their text.
/// Chinese, Japanese and Korean, which <c>simple</c> does not split into words, are indexed as bigrams
/// (<see cref="SearchCjk"/>) in the same vectors, or matched as substrings in small tables.
/// </summary>
/// <remarks>
/// <para>
/// The column side: <see cref="WeightedVectorSql"/> gives the expression of a stored generated column, and
/// <see cref="SearchEntityTypeBuilderExtensions"/> maps it in an EF Core model with its GIN index. The query side: <see cref="Build"/> turns a <see cref="SearchQueryPlan"/> into a match and a rank
/// expression for one table. The thread message search uses both; a consumer with its own message table does the same
/// for its columns.
/// </para>
/// <para>
/// Ranking: <c>ts_rank_cd</c> (cover density, normalised by the log of the text's length) with
/// <see cref="RankWeights"/>. Per conversation, see <see cref="ConversationScoreSql"/>.
/// </para>
/// </remarks>
public static class PostgresTextSearch
{
    /// <summary>The text-search configuration: <c>simple</c>.</summary>
    public const string Configuration = "simple";

    /// <summary>Default characters indexed from one source of a vector.</summary>
    public const int DefaultMaxIndexedLength = 100_000;

    /// <summary>
    /// <c>ts_rank_cd</c> weights in PostgreSQL order {D, C, B, A}: identifiers 0.1, tool output 0.2, assistant text 0.4,
    /// user text 1.0.
    /// </summary>
    public const string RankWeights = "ARRAY[0.1, 0.2, 0.4, 1.0]::float4[]";

    /// <summary>
    /// The expression of a stored generated <c>tsvector</c> column: each source lowercased and split by the
    /// <c>simple</c> configuration, labelled with its weight, concatenated.
    /// </summary>
    public static string WeightedVectorSql(IEnumerable<PostgresVectorSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var parts = sources.Select(s =>
        {
            if (s.Weight is not ('A' or 'B' or 'C' or 'D'))
            {
                throw new ArgumentException($"Weight must be A, B, C or D, not '{s.Weight}'.", nameof(sources));
            }

            return $"setweight(to_tsvector('{Configuration}'::regconfig, left(coalesce({s.Expression}, ''), {s.MaxLength})), '{s.Weight}')";
        }).ToList();
        if (parts.Count == 0)
        {
            throw new ArgumentException("At least one source is needed.", nameof(sources));
        }

        return string.Join(" || ", parts);
    }

    /// <summary>
    /// Match and rank expressions for <paramref name="plan"/> in <paramref name="target"/>. Parameter names start with
    /// <paramref name="parameterPrefix"/> (letters only), so several builds can share one command.
    /// </summary>
    public static PostgresTextSearchSql Build(SearchQueryPlan plan, PostgresTextSearchTarget target, string parameterPrefix = "s")
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(target);
        if (plan.IsEmpty)
        {
            throw new ArgumentException("The plan has nothing to search for.", nameof(plan));
        }

        if (string.IsNullOrEmpty(parameterPrefix) || !parameterPrefix.All(char.IsAsciiLetter))
        {
            throw new ArgumentException("The parameter prefix must be ASCII letters.", nameof(parameterPrefix));
        }

        if (target.Vectors.Count == 0)
        {
            throw new ArgumentException("At least one vector is needed.", nameof(target));
        }

        var parameters = new List<NpgsqlParameter>();
        string Add(string value)
        {
            var name = $"{parameterPrefix}{parameters.Count}";
            parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Text) { Value = value });
            return "@" + name;
        }

        var any = plan.Kind == SearchQueryKind.AnyTerms;
        var vectorQueries = new List<string>();
        var substringMatches = new List<string>();
        var substringRanks = new List<string>();

        foreach (var clause in plan.Clauses)
        {
            if (clause.IsCjk && !target.CjkInVectors)
            {
                var (match, rank) = SubstringClause(clause.Text, target.SubstringColumns, Add);
                substringMatches.Add(match);
                substringRanks.Add(rank);
                continue;
            }

            vectorQueries.Add(clause.IsCjk ? CjkClause(clause.Text, Add) : VectorClause(clause, Add));
        }

        var matchParts = new List<string>();
        var rankParts = new List<string>();
        if (vectorQueries.Count > 0)
        {
            var query = "(" + string.Join(any ? " || " : " && ", vectorQueries) + ")";
            matchParts.Add("(" + string.Join(" OR ", target.Vectors.Select(v => $"{v} @@ {query}")) + ")");
            rankParts.AddRange(target.Vectors.Select(v => $"ts_rank_cd({RankWeights}, {v}, {query}, 1)"));
        }

        matchParts.AddRange(substringMatches);
        rankParts.AddRange(substringRanks);

        var matchSql = "(" + string.Join(any ? " OR " : " AND ", matchParts) + ")";
        var rankSql = "(" + string.Join(" + ", rankParts) + ")::float8";
        return new PostgresTextSearchSql(matchSql, rankSql, parameters);
    }

    /// <summary>
    /// A conversation's score from its matching messages: the best message rank, plus a little for each further
    /// matching message (with diminishing returns), minus a term that grows with the conversation's length, so a
    /// short conversation about the subject beats a long one that mentions it in passing.
    /// </summary>
    /// <param name="bestRank">SQL of the best message rank (e.g. <c>max(rank)</c>).</param>
    /// <param name="matchCount">SQL of how many messages matched.</param>
    /// <param name="messageCount">SQL of how many messages the conversation has.</param>
    public static string ConversationScoreSql(string bestRank, string matchCount, string messageCount)
        => $"round(({bestRank} * (1 + 0.15 * ln({matchCount}::float8)) - 0.01 * ln(1 + {messageCount}::float8))::numeric, 6)";

    /// <summary>
    /// The pattern for <c>LIKE</c> / <c>ILIKE</c> that finds <paramref name="text"/> anywhere, with <c>%</c>, <c>_</c> and <c>\</c>
    /// escaped.
    /// </summary>
    public static string ContainsPattern(string text)
        => "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    private static string VectorClause(SearchQueryClause clause, Func<string, string> add)
    {
        if (clause.IsPhrase)
        {
            return $"phraseto_tsquery('{Configuration}', {add(clause.Text)})";
        }

        var plain = $"plainto_tsquery('{Configuration}', {add(clause.Text)})";
        if (!clause.IsIdentifier)
        {
            return plain;
        }

        // The identifier as written, or its words in order (from the identifiers source)
        var words = $"phraseto_tsquery('{Configuration}', {add(string.Join(' ', clause.IdentifierWords))})";
        return $"({plain} || {words})";
    }

    private static string CjkClause(string text, Func<string, string> add)
    {
        var bigrams = SearchCjk.QueryBigrams(text);
        // One character: a bigram starting with it, or a run that ends with it (indexed on its own)
        return bigrams.Count == 1 && bigrams[0].Length == 1
            ? $"to_tsquery('{Configuration}', {add(bigrams[0] + ":*")})"
            : $"phraseto_tsquery('{Configuration}', {add(string.Join(' ', bigrams))})";
    }

    private static (string Match, string Rank) SubstringClause(
        string text, IReadOnlyList<PostgresSubstringColumn> columns, Func<string, string> add)
    {
        if (columns.Count == 0)
        {
            throw new ArgumentException("CJK clauses need substring columns when the vectors do not index CJK.", nameof(columns));
        }

        // CJK has no case: LIKE, which is cheaper than ILIKE and served by a gin_trgm_ops index from three characters
        var pattern = add(ContainsPattern(text));
        var matches = columns.Select(c => $"{c.Expression} LIKE {pattern}").ToList();
        var ranks = columns.Select(c => $"(CASE WHEN {c.Expression} LIKE {pattern} THEN 0.1 * ({c.Weight}) ELSE 0 END)").ToList();
        return ("(" + string.Join(" OR ", matches) + ")", "(" + string.Join(" + ", ranks) + ")");
    }
}
