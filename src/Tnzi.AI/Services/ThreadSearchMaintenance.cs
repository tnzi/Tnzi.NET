namespace Tnzi.AI.Services;

/// <summary>
/// The periodic upkeep of conversation search: derives the search columns of messages written before search existed,
/// and rebuilds the spelling vocabulary from every <see cref="ISearchVocabularySource"/>.
/// </summary>
public interface IThreadSearchMaintenance
{
    /// <summary>
    /// Derives <see cref="AgentThreadMessage.SearchIdentifiers"/>, <see cref="AgentThreadMessage.SearchCjk"/> and
    /// <see cref="AgentThreadMessage.SearchToolText"/> for
    /// up to <paramref name="maxMessages"/> messages that have none yet. Returns how many it did.
    /// </summary>
    Task<int> BackfillAsync(int maxMessages, CancellationToken ct = default);

    /// <summary>Replaces the vocabulary with the merged words of all sources. Returns how many words it holds.</summary>
    Task<int> RefreshVocabularyAsync(CancellationToken ct = default);
}

/// <inheritdoc cref="IThreadSearchMaintenance"/>
public class ThreadSearchMaintenance : IThreadSearchMaintenance
{
    private const int BatchSize = 500;

    private readonly IRepository<AgentThreadMessage, Guid> _messages;
    private readonly IRepository<SearchTerm, Guid> _terms;
    private readonly IEnumerable<ISearchVocabularySource> _sources;
    private readonly ILogger<ThreadSearchMaintenance> _logger;
    private readonly IUnitOfWorkManager? _unitOfWorkManager;

    public ThreadSearchMaintenance(
        IRepository<AgentThreadMessage, Guid> messages,
        IRepository<SearchTerm, Guid> terms,
        IEnumerable<ISearchVocabularySource> sources,
        ILogger<ThreadSearchMaintenance> logger,
        IUnitOfWorkManager? unitOfWorkManager = null)
    {
        _messages = Check.NotNull(messages);
        _terms = Check.NotNull(terms);
        _sources = Check.NotNull(sources);
        _logger = Check.NotNull(logger);
        _unitOfWorkManager = unitOfWorkManager;
    }

    /// <inheritdoc />
    public async Task<int> BackfillAsync(int maxMessages, CancellationToken ct = default)
    {
        var done = 0;
        while (done < maxMessages)
        {
            var batch = await _messages.AsQueryable()
                .IgnoreQueryFilters()
                .Where(m => m.SearchIdentifiers == null)
                .OrderBy(m => m.Id)
                .Select(m => new { m.Id, m.Content, m.ToolCalls })
                .Take(Math.Min(BatchSize, maxMessages - done))
                .ToListAsync(ct);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var row in batch)
            {
                var text = ThreadMessageSearchText.For(row.Content, row.ToolCalls);
                await _messages.AsQueryable()
                    .IgnoreQueryFilters()
                    .Where(m => m.Id == row.Id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(m => m.SearchIdentifiers, text.Identifiers)
                        .SetProperty(m => m.SearchCjk, text.Cjk)
                        .SetProperty(m => m.SearchToolText, text.ToolText), ct);
            }

            done += batch.Count;
        }

        if (done > 0)
        {
            _logger.LogInformation("Derived the search columns of {Count} messages written before conversation search", done);
        }

        return done;
    }

    /// <inheritdoc />
    public async Task<int> RefreshVocabularyAsync(CancellationToken ct = default)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in _sources)
        {
            await foreach (var word in source.ReadAsync(ct))
            {
                var term = word.Term.ToLowerInvariant();
                if (SearchSpelling.IsCorrectable(term) && word.DocumentCount > 0)
                {
                    counts[term] = counts.TryGetValue(term, out var n) ? n + word.DocumentCount : word.DocumentCount;
                }
            }
        }

        // One transaction: searches never see the vocabulary half replaced, and a failure keeps the old one.
        if (_unitOfWorkManager is null)
        {
            await ReplaceVocabularyAsync(counts, ct);
        }
        else
        {
            _unitOfWorkManager.EnableTransaction();
            try
            {
                await ReplaceVocabularyAsync(counts, ct);
                await _unitOfWorkManager.CommitTransactionAsync(ct);
            }
            catch
            {
                await _unitOfWorkManager.RollbackTransactionAsync(CancellationToken.None);
                throw;
            }
        }

        _logger.LogInformation("Conversation search vocabulary rebuilt with {Count} words", counts.Count);
        return counts.Count;
    }

    private async Task ReplaceVocabularyAsync(Dictionary<string, int> counts, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await _terms.EnsureTransactionStartedAsync(ct);
        await _terms.AsQueryable().ExecuteDeleteAsync(ct);
        foreach (var chunk in counts.Chunk(1000))
        {
            var rows = chunk.Select(c => new SearchTerm { Term = c.Key, DocumentCount = c.Value, RefreshedTime = now }).ToList();
            await _terms.InsertManyAsync(rows, ct);
            await _terms.SaveChangesAsync(ct);
            // Out of the change tracker: a vocabulary has tens of thousands of rows
            foreach (var row in rows)
            {
                _terms.Discard(row);
            }
        }
    }
}

/// <summary>
/// The thread messages as a vocabulary source: on PostgreSQL the words of their search vector (<c>ts_stat</c>), elsewhere
/// the words of their text, read in batches.
/// </summary>
public class ThreadMessageVocabularySource : ISearchVocabularySource
{
    private const int BatchSize = 2000;

    private readonly IRepository<AgentThreadMessage, Guid> _messages;
    private readonly IServiceProvider _serviceProvider;

    public ThreadMessageVocabularySource(IRepository<AgentThreadMessage, Guid> messages, IServiceProvider serviceProvider)
    {
        _messages = Check.NotNull(messages);
        _serviceProvider = Check.NotNull(serviceProvider);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<SearchSpellingCandidate> ReadAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var db = SearchDbContexts.For<AgentThreadMessage>(_serviceProvider);
        if (db is not null && SearchDbContexts.IsPostgres(db))
        {
            var table = SearchTable.For<AgentThreadMessage>(db);
            var sql = SearchVocabulary.PostgresStatSql(
                $"SELECT {table.Column(Entities.Configs.AgentThreadMessageConfiguration.SearchVectorProperty)} FROM {table.Name}");
            await foreach (var row in db.Database.SqlQueryRaw<SearchSpellingCandidate>(sql).AsAsyncEnumerable().WithCancellation(ct))
            {
                yield return row;
            }

            yield break;
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var skip = 0;
        while (true)
        {
            var batch = await _messages.AsQueryable().IgnoreQueryFilters()
                .OrderBy(m => m.Id)
                .Select(m => new { m.Content, m.SearchToolText })
                .Skip(skip)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var row in batch)
            {
                SearchVocabulary.CountWords(row.Content + " " + ThreadMessageSearchText.ToolTextBody(row.SearchToolText), counts);
            }

            skip += batch.Count;
        }

        foreach (var (term, count) in counts)
        {
            yield return new SearchSpellingCandidate(term, count);
        }
    }
}
