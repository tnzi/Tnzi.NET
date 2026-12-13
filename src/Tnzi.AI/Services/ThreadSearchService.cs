using System.Linq.Expressions;
using Npgsql;
using Tnzi.AI.Entities.Configs;
using NpgsqlTypes;

namespace Tnzi.AI.Services;

/// <summary>
/// <see cref="IThreadSearchService"/>: PostgreSQL ranks in the database over the message table's two search vectors
/// (text, tool output; CJK as bigrams inside them); other databases narrow with <c>LIKE</c> and rank in memory.
/// </summary>
public class ThreadSearchService : ApplicationService, IThreadSearchService
{
    private const int MaxSpellingCandidates = 50;

    private readonly IRepository<AgentThread, Guid> _threads;
    private readonly IRepository<AgentThreadMessage, Guid> _messages;
    private readonly IRepository<SearchTerm, Guid>? _terms;
    private readonly IOptionsMonitor<ThreadSearchOptions> _options;
    private readonly ICurrentTenant? _currentTenant;

    public ThreadSearchService(
        IRepository<AgentThread, Guid> threads,
        IRepository<AgentThreadMessage, Guid> messages,
        IOptionsMonitor<ThreadSearchOptions> options,
        IServiceProvider serviceProvider,
        IRepository<SearchTerm, Guid>? terms = null,
        ICurrentTenant? currentTenant = null)
        : base(serviceProvider)
    {
        _threads = Check.NotNull(threads);
        _messages = Check.NotNull(messages);
        _options = Check.NotNull(options);
        _terms = terms;
        _currentTenant = currentTenant;
    }

    /// <inheritdoc />
    public async Task<Result<ThreadSearchResultDto>> SearchAsync(ThreadSearchQueryDto query, Guid userId, CancellationToken ct = default)
    {
        Check.NotNull(query);
        var options = _options.CurrentValue;
        var plan = SearchQueryPlanner.Plan(query.Query, new SearchQueryPlannerOptions
        {
            MaxQueryLength = options.MaxQueryLength,
            MaxClauses = options.MaxQueryTerms
        });
        if (plan.IsEmpty)
        {
            return Ok(new ThreadSearchResultDto());
        }

        SearchCursor? cursor = null;
        if (!string.IsNullOrEmpty(query.Cursor) && !SearchCursor.TryDecode(query.Cursor, out cursor))
        {
            return Fail<ThreadSearchResultDto>("The search cursor is not valid.", 400, ErrorCodes.InvalidSearchCursor);
        }

        var scope = new SearchScope(userId, query.Scope, query.Status, query.AgentIds?.Distinct().ToList(), query.Limit, cursor);
        var page = await SearchPageAsync(plan, scope, ct);
        page.Literal = plan.Kind == SearchQueryKind.Literal;
        page.Truncated = plan.Truncated;

        if (page.Items.Count > 0 || cursor is not null || query.Exact || !options.SpellingCorrection)
        {
            return Ok(page);
        }

        var corrections = await FindCorrectionsAsync(plan, options, ct);
        if (corrections.Count == 0)
        {
            return Ok(page);
        }

        var corrected = plan.WithReplacedWords(corrections.ToDictionary(c => c.From, c => c.To, StringComparer.OrdinalIgnoreCase));
        var correctedPage = await SearchPageAsync(corrected, scope, ct);
        if (correctedPage.Items.Count == 0)
        {
            // The vocabulary is everyone's: a correction that finds nothing the user may see is not shown
            return Ok(page);
        }

        correctedPage.Literal = corrected.Kind == SearchQueryKind.Literal;
        correctedPage.Truncated = corrected.Truncated;
        correctedPage.Correction = new ThreadSearchCorrectionDto
        {
            Original = plan.Normalized,
            Corrected = corrected.Normalized,
            Terms = corrections.Select(c => new ThreadSearchCorrectionTermDto { From = c.From, To = c.To }).ToList()
        };
        return Ok(correctedPage);
    }

    /// <inheritdoc />
    public async Task<Result<ThreadFindResultDto>> FindInThreadAsync(Guid threadId, string text, Guid userId, CancellationToken ct = default)
    {
        var options = _options.CurrentValue;
        var needle = (text ?? string.Empty).Trim();
        if (needle.Length > options.MaxQueryLength)
        {
            needle = needle[..options.MaxQueryLength];
        }

        var owned = await _threads.AsQueryable()
            .AnyAsync(t => t.Id == threadId && t.CreatorId == userId, ct);
        if (!owned)
        {
            return Fail<ThreadFindResultDto>("Thread not found", 404, ErrorCodes.ThreadNotFound);
        }

        if (needle.Length == 0)
        {
            return Ok(new ThreadFindResultDto());
        }

        var q = needle.ToLowerInvariant();
        var separator = ThreadMessageSearchText.ToolTextSeparator.ToString();
        var rows = await _messages.AsQueryable()
            .Where(m => m.ThreadId == threadId)
            .Select(m => new
            {
                m.Id,
                m.Order,
                Content = m.Content.ToLower(),
                // The tool text without the identifier words appended to it: counts are of what the tool calls said
                Tool = m.SearchToolText == null
                    ? ""
                    : m.SearchToolText.Contains(separator)
                        ? m.SearchToolText.Substring(0, m.SearchToolText.IndexOf(separator)).ToLower()
                        : m.SearchToolText.ToLower()
            })
            .Where(m => m.Content.Contains(q) || m.Tool.Contains(q))
            .OrderBy(m => m.Order)
            .Select(m => new
            {
                m.Id,
                m.Order,
                Count = (m.Content.Length - m.Content.Replace(q, "").Length) / q.Length
                    + (m.Tool.Length - m.Tool.Replace(q, "").Length) / q.Length
            })
            .Take(options.FindMaxMessages + 1)
            .ToListAsync(ct);

        var complete = rows.Count <= options.FindMaxMessages;
        var hits = rows.Take(options.FindMaxMessages)
            .Where(r => r.Count > 0)
            .Select(r => new ThreadFindHitDto { MessageId = r.Id, Order = r.Order, Count = r.Count })
            .ToList();
        return Ok(new ThreadFindResultDto { Total = hits.Sum(h => h.Count), Complete = complete, Hits = hits });
    }

    private sealed record SearchScope(
        Guid UserId, ThreadSearchScope Scope, ThreadListStatus Status, List<Guid>? AgentIds, int Limit, SearchCursor? Cursor);

    private sealed record ThreadScore(Guid ThreadId, decimal Score, DateTime LastActivityTime, Guid? MessageId, int MatchCount, bool TitleMatched);

    private async Task<ThreadSearchResultDto> SearchPageAsync(SearchQueryPlan plan, SearchScope scope, CancellationToken ct)
    {
        var dbContext = ResolveDbContext();
        var ranked = dbContext is not null && SearchDbContexts.IsPostgres(dbContext)
            ? await RankOnPostgresAsync(dbContext, plan, scope, ct)
            : await RankInMemoryAsync(plan, scope, ct);

        var hasMore = ranked.Count > scope.Limit;
        var page = ranked.Take(scope.Limit).ToList();
        var items = await DescribeAsync(page, plan, scope, ct);
        var last = page.LastOrDefault();
        return new ThreadSearchResultDto
        {
            Items = items,
            NextCursor = hasMore && last is not null ? new SearchCursor(last.Score, last.LastActivityTime, last.ThreadId).Encode() : null
        };
    }

    // ---- PostgreSQL ------------------------------------------------------------------------------------------

    private sealed class PgRankRow
    {
        public Guid ThreadId { get; set; }
        public DateTime LastActivityTime { get; set; }
        public decimal Score { get; set; }
        public Guid? MessageId { get; set; }
        public long Hits { get; set; }
        public bool TitleHit { get; set; }
    }

    private async Task<List<ThreadScore>> RankOnPostgresAsync(DbContext db, SearchQueryPlan plan, SearchScope scope, CancellationToken ct)
    {
        var message = Table<AgentThreadMessage>(db);
        var thread = Table<AgentThread>(db);
        string M(string property) => "m." + message.Column(property);
        string T(string property) => "t." + thread.Column(property);

        var vectors = new List<string> { M(AgentThreadMessageConfiguration.SearchVectorProperty) };
        if (scope.Scope == ThreadSearchScope.All)
        {
            vectors.Add(M(AgentThreadMessageConfiguration.SearchToolVectorProperty));
        }

        var messageSql = PostgresTextSearch.Build(plan, new PostgresTextSearchTarget { Vectors = vectors, CjkInVectors = true }, "m");
        var title = $"coalesce({T(nameof(AgentThread.Title))}, '')";
        var titleSql = PostgresTextSearch.Build(plan, new PostgresTextSearchTarget
        {
            Vectors = [$"to_tsvector('{PostgresTextSearch.Configuration}'::regconfig, {title})"],
            SubstringColumns = [new PostgresSubstringColumn(title)]
        }, "t");

        var parameters = new List<NpgsqlParameter>(messageSql.Parameters);
        parameters.AddRange(titleSql.Parameters);
        parameters.Add(new NpgsqlParameter("user_id", NpgsqlDbType.Uuid) { Value = scope.UserId });
        parameters.Add(new NpgsqlParameter("listed", NpgsqlDbType.Integer) { Value = (int)ThreadListing.Listed });
        parameters.Add(new NpgsqlParameter("take", NpgsqlDbType.Integer) { Value = scope.Limit + 1 });
        parameters.Add(new NpgsqlParameter("ranked", NpgsqlDbType.Integer) { Value = _options.CurrentValue.MaxRankedMessages });

        var visible = new List<string>
        {
            $"{T(nameof(AgentThread.CreatorId))} = @user_id",
            $"{T(nameof(AgentThread.Listing))} = @listed",
            $"NOT {T(nameof(AgentThread.IsDeleted))}"
        };
        if (thread.HasColumn(nameof(AgentThread.TenantId)))
        {
            visible.Add($"{T(nameof(AgentThread.TenantId))} IS NOT DISTINCT FROM @current_tenant");
            parameters.Add(new NpgsqlParameter("current_tenant", NpgsqlDbType.Uuid) { Value = (object?)_currentTenant?.Id ?? DBNull.Value });
        }

        if (scope.Status == ThreadListStatus.Active)
        {
            visible.Add($"{T(nameof(AgentThread.ArchivedTime))} IS NULL");
        }
        else if (scope.Status == ThreadListStatus.Archived)
        {
            visible.Add($"{T(nameof(AgentThread.ArchivedTime))} IS NOT NULL");
        }

        if (scope.AgentIds is { Count: > 0 })
        {
            visible.Add($"{T(nameof(AgentThread.AgentId))} = ANY(@agent_ids)");
            parameters.Add(new NpgsqlParameter("agent_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = scope.AgentIds.ToArray() });
        }

        var cursorFilter = string.Empty;
        if (scope.Cursor is { } cursor)
        {
            cursorFilter = "WHERE (score, last_activity, thread_id) < (@cursor_score, @cursor_time, @cursor_id)";
            parameters.Add(new NpgsqlParameter("cursor_score", NpgsqlDbType.Numeric) { Value = cursor.Score });
            parameters.Add(new NpgsqlParameter("cursor_time", NpgsqlDbType.TimestampTz) { Value = DateTime.SpecifyKind(cursor.UpdatedAt, DateTimeKind.Utc) });
            parameters.Add(new NpgsqlParameter("cursor_id", NpgsqlDbType.Uuid) { Value = cursor.Id });
        }

        var where = string.Join(" AND ", visible);
        var threadId = M(nameof(AgentThreadMessage.ThreadId));
        var score = PostgresTextSearch.ConversationScoreSql("c.best", "greatest(c.hits, 1)",
            $"(SELECT count(*) FROM {message.Name} x WHERE x.{message.Column(nameof(AgentThreadMessage.ThreadId))} = c.thread_id)");
        // Matching runs on the GIN indexes alone; ranking reads every matching row's vectors, so only the most recent
        // matches are ranked (a word common enough to exceed that says little about which conversation is meant)
        var sql = $"""
            WITH matched AS MATERIALIZED (
                SELECT m.{message.Column("Id")} AS message_id, {threadId} AS thread_id, {M(nameof(AgentThreadMessage.Order))} AS ord
                FROM {message.Name} m
                JOIN {thread.Name} t ON t.{thread.Column("Id")} = {threadId}
                WHERE {where} AND {messageSql.Match}
                ORDER BY {M(nameof(AgentThreadMessage.CreationTime))} DESC
                LIMIT @ranked
            ),
            ranked AS (
                SELECT x.thread_id, x.message_id, x.ord, {messageSql.Rank} AS rank
                FROM matched x
                JOIN {message.Name} m ON m.{message.Column("Id")} = x.message_id
            ),
            per_thread AS (
                SELECT thread_id, max(rank) AS best, count(*) AS hits,
                       (array_agg(message_id ORDER BY rank DESC, ord DESC))[1] AS message_id
                FROM ranked GROUP BY thread_id
            ),
            titled AS (
                SELECT t.{thread.Column("Id")} AS thread_id, {titleSql.Rank} AS title_rank
                FROM {thread.Name} t
                WHERE {where} AND {titleSql.Match}
            ),
            candidates AS (
                SELECT t.{thread.Column("Id")} AS thread_id, {T(nameof(AgentThread.LastActivityTime))} AS last_activity,
                       coalesce(p.best, 0) + CASE WHEN ti.thread_id IS NULL THEN 0 ELSE 0.05 + 0.5 * ti.title_rank END AS best,
                       coalesce(p.hits, 0) AS hits, p.message_id, ti.thread_id IS NOT NULL AS title_hit
                FROM {thread.Name} t
                LEFT JOIN per_thread p ON p.thread_id = t.{thread.Column("Id")}
                LEFT JOIN titled ti ON ti.thread_id = t.{thread.Column("Id")}
                WHERE (p.thread_id IS NOT NULL OR ti.thread_id IS NOT NULL)
            ),
            scored AS (
                SELECT c.thread_id, c.last_activity, c.hits, c.message_id, c.title_hit, {score} AS score
                FROM candidates c
            )
            SELECT thread_id AS "ThreadId", last_activity AS "LastActivityTime", score AS "Score",
                   message_id AS "MessageId", hits AS "Hits", title_hit AS "TitleHit"
            FROM scored
            {cursorFilter}
            ORDER BY score DESC, last_activity DESC, thread_id DESC
            LIMIT @take
            """;

        var rows = await db.Database.SqlQueryRaw<PgRankRow>(sql, parameters.Cast<object>().ToArray()).ToListAsync(ct);
        return rows.Select(r => new ThreadScore(
                r.ThreadId, r.Score, DateTime.SpecifyKind(r.LastActivityTime, DateTimeKind.Utc), r.MessageId, (int)r.Hits, r.TitleHit))
            .ToList();
    }

    // ---- Other databases ---------------------------------------------------------------------------------------

    private async Task<List<ThreadScore>> RankInMemoryAsync(SearchQueryPlan plan, SearchScope scope, CancellationToken ct)
    {
        var options = _options.CurrentValue;
        var threads = VisibleThreads(scope);
        var includeTools = scope.Scope == ThreadSearchScope.All;
        var messageFilter = CoarseFilter(plan, includeTools);

        var candidates = await _messages.AsQueryable()
            .Where(m => threads.Any(t => t.Id == m.ThreadId))
            .Where(messageFilter)
            .OrderByDescending(m => m.CreationTime)
            .Select(m => new
            {
                m.Id,
                m.ThreadId,
                m.Order,
                m.Role,
                m.Content,
                m.SearchIdentifiers,
                ToolText = includeTools ? m.SearchToolText : null
            })
            .Take(options.FallbackMaxCandidates)
            .ToListAsync(ct);

        var perThread = candidates
            .Select(c => new
            {
                c.ThreadId,
                c.Id,
                c.Order,
                Rank = SearchTextMatcher.Score(plan,
                [
                    new SearchTextField(c.Content, RoleWeight(c.Role)),
                    new SearchTextField(ThreadMessageSearchText.ToolTextBody(c.ToolText), 0.2),
                    new SearchTextField(c.SearchIdentifiers, 0.1, IsIdentifiers: true)
                ])
            })
            .Where(c => c.Rank > 0)
            .GroupBy(c => c.ThreadId)
            .ToDictionary(g => g.Key, g =>
            {
                var best = g.OrderByDescending(x => x.Rank).ThenByDescending(x => x.Order).First();
                return (Best: best.Rank, Hits: g.Count(), MessageId: best.Id);
            });

        var titleTerms = plan.Clauses.Select(c => c.Text.ToLower()).ToList();
        var titleCandidates = await threads
            .Where(TitleFilter(titleTerms))
            .Select(t => new { t.Id, t.Title })
            .Take(options.FallbackMaxCandidates)
            .ToListAsync(ct);
        var titled = titleCandidates
            .Select(t => (t.Id, Rank: SearchTextMatcher.Score(plan, [new SearchTextField(t.Title, 1.0)])))
            .Where(t => t.Rank > 0)
            .ToDictionary(t => t.Id, t => t.Rank);

        var ids = perThread.Keys.Union(titled.Keys).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var info = await _threads.AsQueryable()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.LastActivityTime, Count = _messages.AsQueryable().Count(m => m.ThreadId == t.Id) })
            .ToListAsync(ct);

        return info
            .Select(t =>
            {
                var hasHits = perThread.TryGetValue(t.Id, out var hit);
                var titleRank = titled.TryGetValue(t.Id, out var r) ? 0.05 + 0.5 * r : 0;
                var score = SearchTextMatcher.ConversationScore((hasHits ? hit.Best : 0) + titleRank, hasHits ? hit.Hits : 1, t.Count);
                return new ThreadScore(t.Id, score, t.LastActivityTime, hasHits ? hit.MessageId : null, hasHits ? hit.Hits : 0, titled.ContainsKey(t.Id));
            })
            .Where(s => scope.Cursor is null || scope.Cursor.IsBefore(s.Score, s.LastActivityTime, s.ThreadId))
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => s.LastActivityTime)
            .ThenByDescending(s => s.ThreadId)
            .Take(scope.Limit + 1)
            .ToList();
    }

    private IQueryable<AgentThread> VisibleThreads(SearchScope scope)
    {
        var threads = _threads.AsQueryable()
            .Where(t => t.CreatorId == scope.UserId && t.Listing == ThreadListing.Listed);
        threads = scope.Status switch
        {
            ThreadListStatus.Active => threads.Where(t => t.ArchivedTime == null),
            ThreadListStatus.Archived => threads.Where(t => t.ArchivedTime != null),
            _ => threads
        };
        if (scope.AgentIds is { Count: > 0 } agentIds)
        {
            threads = threads.Where(t => t.AgentId != null && agentIds.Contains(t.AgentId.Value));
        }

        return threads;
    }

    /// <summary>
    /// A <c>LIKE</c> filter that every match passes (it may let through more: word boundaries and phrases are checked
    /// in memory). AND of the clauses for a literal query, OR otherwise.
    /// </summary>
    private static Expression<Func<AgentThreadMessage, bool>> CoarseFilter(SearchQueryPlan plan, bool includeTools)
    {
        var m = Expression.Parameter(typeof(AgentThreadMessage), "m");
        Expression? combined = null;
        foreach (var clause in plan.Clauses)
        {
            var terms = new List<string> { clause.Text.ToLowerInvariant() };
            if (clause.IsIdentifier)
            {
                terms.Add(string.Join(' ', clause.IdentifierWords));
            }

            Expression? clauseExpr = null;
            foreach (var term in terms)
            {
                Expression<Func<AgentThreadMessage, bool>> one = includeTools
                    ? x => x.Content.ToLower().Contains(term)
                        || (x.SearchIdentifiers != null && x.SearchIdentifiers.Contains(term))
                        || (x.SearchToolText != null && x.SearchToolText.ToLower().Contains(term))
                    : x => x.Content.ToLower().Contains(term)
                        || (x.SearchIdentifiers != null && x.SearchIdentifiers.Contains(term));
                var body = new ParameterReplacer(one.Parameters[0], m).Visit(one.Body);
                clauseExpr = clauseExpr is null ? body : Expression.OrElse(clauseExpr, body);
            }

            combined = combined is null
                ? clauseExpr
                : plan.Kind == SearchQueryKind.Literal ? Expression.AndAlso(combined, clauseExpr!) : Expression.OrElse(combined, clauseExpr!);
        }

        return Expression.Lambda<Func<AgentThreadMessage, bool>>(combined ?? Expression.Constant(false), m);
    }

    private static Expression<Func<AgentThread, bool>> TitleFilter(List<string> terms)
    {
        var t = Expression.Parameter(typeof(AgentThread), "t");
        Expression? combined = null;
        foreach (var term in terms)
        {
            Expression<Func<AgentThread, bool>> one = x => x.Title != null && x.Title.ToLower().Contains(term);
            var body = new ParameterReplacer(one.Parameters[0], t).Visit(one.Body);
            combined = combined is null ? body : Expression.OrElse(combined, body);
        }

        return Expression.Lambda<Func<AgentThread, bool>>(combined ?? Expression.Constant(false), t);
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    private static double RoleWeight(string role) => role switch
    {
        MessageRole.User => 1.0,
        MessageRole.Assistant => 0.4,
        _ => 0.2
    };

    // ---- Results ---------------------------------------------------------------------------------------------

    private async Task<List<ThreadSearchHitDto>> DescribeAsync(
        List<ThreadScore> page, SearchQueryPlan plan, SearchScope scope, CancellationToken ct)
    {
        if (page.Count == 0)
        {
            return [];
        }

        var threadIds = page.Select(p => p.ThreadId).ToList();
        var threads = await _threads.AsQueryable()
            .Where(t => threadIds.Contains(t.Id))
            .Select(t => new { t.Id, t.Title, t.AgentId, t.Origin, t.LastUserMessageTime, t.ArchivedTime })
            .ToDictionaryAsync(t => t.Id, ct);

        var messageIds = page.Where(p => p.MessageId.HasValue).Select(p => p.MessageId!.Value).ToList();
        var includeTools = scope.Scope == ThreadSearchScope.All;
        var messages = messageIds.Count == 0
            ? []
            : await _messages.AsQueryable()
                .Where(m => messageIds.Contains(m.Id))
                .Select(m => new { m.Id, m.Order, m.Role, m.Content, ToolText = includeTools ? m.SearchToolText : null })
                .ToDictionaryAsync(m => m.Id, ct);

        var terms = plan.HighlightTerms();
        var hits = new List<ThreadSearchHitDto>(page.Count);
        foreach (var item in page)
        {
            if (!threads.TryGetValue(item.ThreadId, out var thread))
            {
                continue;
            }

            SearchSnippetResult snippet;
            string? role = null;
            int? order = null;
            if (item.MessageId is { } messageId && messages.TryGetValue(messageId, out var message))
            {
                role = message.Role;
                order = message.Order;
                snippet = SearchSnippet.Build(message.Content, terms);
                if (snippet.Highlights.Count == 0 && message.ToolText is not null)
                {
                    var toolSnippet = SearchSnippet.Build(ThreadMessageSearchText.ToolTextBody(message.ToolText), terms);
                    if (toolSnippet.Highlights.Count > 0)
                    {
                        snippet = toolSnippet;
                    }
                }
            }
            else
            {
                snippet = SearchSnippet.Build(thread.Title, terms);
            }

            hits.Add(new ThreadSearchHitDto
            {
                ThreadId = item.ThreadId,
                Title = thread.Title,
                AgentId = thread.AgentId,
                Origin = thread.Origin,
                LastActivityTime = item.LastActivityTime,
                LastUserMessageTime = thread.LastUserMessageTime,
                ArchivedTime = thread.ArchivedTime,
                MessageId = order.HasValue ? item.MessageId : null,
                MessageOrder = order,
                Role = role,
                Snippet = snippet.Text,
                Highlights = snippet.Highlights.Select(h => new ThreadSearchHighlightDto { Start = h.Start, Length = h.Length }).ToList(),
                MatchCount = item.MatchCount,
                TitleMatched = item.TitleMatched,
                Score = item.Score
            });
        }

        return hits;
    }

    // ---- Spelling --------------------------------------------------------------------------------------------

    private async Task<List<SearchSpellingCorrection>> FindCorrectionsAsync(SearchQueryPlan plan, ThreadSearchOptions options, CancellationToken ct)
    {
        if (_terms is null)
        {
            return [];
        }

        var corrections = new List<SearchSpellingCorrection>();
        var words = plan.Clauses.Where(c => c.IsPlainWord && SearchSpelling.IsCorrectable(c.Text))
            .Select(c => c.Text.ToLowerInvariant()).Distinct().ToList();
        foreach (var word in words)
        {
            // A word the texts contain is not a typo, even if none of them is the user's
            var known = await _terms.AsQueryable().AnyAsync(t => t.Term == word && t.DocumentCount >= options.SpellingMinDocumentCount, ct);
            if (known)
            {
                continue;
            }

            var candidates = await SpellingCandidatesAsync(word, options, ct);
            var correction = SearchSpelling.Choose(word, candidates, options.SpellingMinSimilarity, options.SpellingMinDocumentCount);
            if (correction is not null)
            {
                corrections.Add(correction);
            }
        }

        return corrections;
    }

    private async Task<List<SearchSpellingCandidate>> SpellingCandidatesAsync(string word, ThreadSearchOptions options, CancellationToken ct)
    {
        // Within the edit distance the similarity floor allows, lengths differ by at most that much
        var slack = Math.Max(1, (int)Math.Floor(word.Length * (1 - options.SpellingMinSimilarity) / options.SpellingMinSimilarity));
        var minLength = Math.Max(SearchSpelling.MinWordLength, word.Length - slack);
        var maxLength = Math.Min(SearchSpelling.MaxWordLength, word.Length + slack);
        var minDocs = options.SpellingMinDocumentCount;

        var db = ResolveDbContext();
        if (db is not null && SearchDbContexts.IsPostgres(db))
        {
            var table = Table<SearchTerm>(db);
            var term = table.Column(nameof(SearchTerm.Term));
            var count = table.Column(nameof(SearchTerm.DocumentCount));
            var sql = $"""
                SELECT {term} AS "Term", {count} AS "DocumentCount"
                FROM {table.Name}
                WHERE {count} >= @min_docs AND length({term}) BETWEEN @min_len AND @max_len
                  AND similarity({term}, @word) > 0.1
                ORDER BY similarity({term}, @word) DESC
                LIMIT {MaxSpellingCandidates}
                """;
            return await db.Database.SqlQueryRaw<SearchSpellingCandidate>(sql,
                    new NpgsqlParameter("word", NpgsqlDbType.Text) { Value = word },
                    new NpgsqlParameter("min_docs", NpgsqlDbType.Integer) { Value = minDocs },
                    new NpgsqlParameter("min_len", NpgsqlDbType.Integer) { Value = minLength },
                    new NpgsqlParameter("max_len", NpgsqlDbType.Integer) { Value = maxLength })
                .ToListAsync(ct);
        }

        // Without trigrams: the words of a close length that share the first or the last letter
        var first = word[..1];
        var lastLetter = word[^1..];
        return await _terms!.AsQueryable()
            .Where(t => t.DocumentCount >= minDocs && t.Term.Length >= minLength && t.Term.Length <= maxLength
                && (t.Term.StartsWith(first) || t.Term.EndsWith(lastLetter)))
            .OrderByDescending(t => t.DocumentCount)
            .Take(MaxSpellingCandidates * 20)
            .Select(t => new SearchSpellingCandidate(t.Term, t.DocumentCount))
            .ToListAsync(ct);
    }

    // ---- Plumbing --------------------------------------------------------------------------------------------

    private DbContext? ResolveDbContext() => SearchDbContexts.For<AgentThreadMessage>(ServiceProvider);

    private static SearchTable Table<TEntity>(DbContext db) => SearchTable.For<TEntity>(db);
}
