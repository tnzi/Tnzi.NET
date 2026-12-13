namespace Tnzi.AI.Services;

/// <summary>
/// Search over the conversations a user owns: across all of them (titles and message text), and inside one.
/// </summary>
/// <remarks>
/// <para>
/// Only the user's own listed conversations are searched (the same set their conversation list shows); nobody
/// else's ever appears, whatever the query. On PostgreSQL the search runs in the database on the weighted search
/// vectors of the message table (CJK indexed as bigrams) (<see cref="PostgresTextSearch"/>); on other databases a coarse
/// <c>LIKE</c> filter narrows the rows and <see cref="SearchTextMatcher"/> ranks them.
/// </para>
/// <para>
/// The query planning, SQL, ranking and spelling pieces are public in <c>Tnzi.AI.Search</c> so that an application
/// keeping conversation messages in a table of its own searches it the same way.
/// </para>
/// </remarks>
public interface IThreadSearchService
{
    /// <summary>
    /// One page of the user's conversations matching <paramref name="query"/>, best first (score, then most recently
    /// active, then id). When nothing matches as typed, retries once with spelling corrections and says so in
    /// <see cref="ThreadSearchResultDto.Correction"/>.
    /// </summary>
    Task<Result<ThreadSearchResultDto>> SearchAsync(ThreadSearchQueryDto query, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Where <paramref name="text"/> occurs (case-insensitive substring, as a browser's find) in conversation
    /// <paramref name="threadId"/>: every stored message, loaded on the page or not, with its count. 404
    /// <c>AI_THREAD_NOT_FOUND</c> when the conversation is not the user's.
    /// </summary>
    Task<Result<ThreadFindResultDto>> FindInThreadAsync(Guid threadId, string text, Guid userId, CancellationToken ct = default);
}
