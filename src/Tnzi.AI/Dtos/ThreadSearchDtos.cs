namespace Tnzi.AI.Dtos;

/// <summary>What a conversation search looks in.</summary>
public enum ThreadSearchScope
{
    /// <summary>What was said: the owner's and the assistant's text, and the identifiers in it. The default.</summary>
    Text = 0,

    /// <summary>Also the tool calls' arguments, results and errors.</summary>
    All = 1
}

/// <summary>
/// A search over the current user's conversations (<c>POST threads/search</c>): titles and message text.
/// </summary>
public class ThreadSearchQueryDto
{
    /// <summary>What to search for. Quotes make a phrase; identifiers, paths, <c>#123</c> and error words make the query literal.</summary>
    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Query { get; set; } = string.Empty;

    /// <summary>Text only (default) or tool output too.</summary>
    public ThreadSearchScope Scope { get; set; } = ThreadSearchScope.Text;

    /// <summary>Results per page, 1 to 50. Default 20.</summary>
    [Range(1, 50)]
    public int Limit { get; set; } = 20;

    /// <summary>The <see cref="ThreadSearchResultDto.NextCursor"/> of the previous page; null for the first page.</summary>
    [MaxLength(200)]
    public string? Cursor { get; set; }

    /// <summary>Only conversations with these agents (as <see cref="ThreadListQueryDto.AgentIds"/>). Null or empty = all.</summary>
    [MaxLength(50)]
    public List<Guid>? AgentIds { get; set; }

    /// <summary>Archive filter. Default <c>All</c>.</summary>
    public ThreadListStatus Status { get; set; } = ThreadListStatus.All;

    /// <summary>
    /// Search exactly what was typed, without spelling correction (the client sends it when the user picks
    /// "search for the original instead"). Default false.
    /// </summary>
    public bool Exact { get; set; }
}

/// <summary>One conversation found by a search, with its best matching message.</summary>
public class ThreadSearchHitDto
{
    /// <summary>The conversation.</summary>
    public Guid ThreadId { get; set; }

    /// <summary>Its title.</summary>
    public string? Title { get; set; }

    /// <summary>Its agent (null when agent-less).</summary>
    public Guid? AgentId { get; set; }

    /// <summary>Where it came from (<see cref="AgentThreadDto.Origin"/>).</summary>
    public string? Origin { get; set; }

    /// <summary>When it last changed (UTC): the tie-break between equal scores, newest first.</summary>
    public DateTime LastActivityTime { get; set; }

    /// <summary>The owner's last message in it (UTC), when there is one.</summary>
    public DateTime? LastUserMessageTime { get; set; }

    /// <summary>When it was archived; null when it is not.</summary>
    public DateTime? ArchivedTime { get; set; }

    /// <summary>The best matching message; null when only the title matched.</summary>
    public Guid? MessageId { get; set; }

    /// <summary>That message's <c>order</c> in the conversation (for paging the transcript to it).</summary>
    public int? MessageOrder { get; set; }

    /// <summary>That message's role (<c>user</c>, <c>assistant</c>, <c>tool</c>).</summary>
    public string? Role { get; set; }

    /// <summary>An excerpt around the match (from the message, or the title when only it matched).</summary>
    public string Snippet { get; set; } = string.Empty;

    /// <summary>Where the matched words are in <see cref="Snippet"/>.</summary>
    public List<ThreadSearchHighlightDto> Highlights { get; set; } = [];

    /// <summary>How many of its messages matched.</summary>
    public int MatchCount { get; set; }

    /// <summary>Whether its title matched too.</summary>
    public bool TitleMatched { get; set; }

    /// <summary>The ranking score (higher first). Comparable within one search only.</summary>
    public decimal Score { get; set; }
}

/// <summary>A highlighted range of a snippet, in UTF-16 code units.</summary>
public class ThreadSearchHighlightDto
{
    /// <summary>Offset in the snippet.</summary>
    public int Start { get; set; }

    /// <summary>Length.</summary>
    public int Length { get; set; }
}

/// <summary>A spelling correction a search applied: it found nothing as typed and searched for this instead.</summary>
public class ThreadSearchCorrectionDto
{
    /// <summary>The query as typed.</summary>
    public string Original { get; set; } = string.Empty;

    /// <summary>The query that was searched (shown as "Showing results for …").</summary>
    public string Corrected { get; set; } = string.Empty;

    /// <summary>Each word replaced.</summary>
    public List<ThreadSearchCorrectionTermDto> Terms { get; set; } = [];
}

/// <summary>One replaced word of a <see cref="ThreadSearchCorrectionDto"/>.</summary>
public class ThreadSearchCorrectionTermDto
{
    /// <summary>As typed.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>Searched instead.</summary>
    public string To { get; set; } = string.Empty;
}

/// <summary>One page of a conversation search.</summary>
public class ThreadSearchResultDto
{
    /// <summary>The conversations, best first.</summary>
    public List<ThreadSearchHitDto> Items { get; set; } = [];

    /// <summary>Pass as <see cref="ThreadSearchQueryDto.Cursor"/> for the next page; null when this is the last.</summary>
    public string? NextCursor { get; set; }

    /// <summary>Set when nothing matched as typed and a corrected query was searched instead.</summary>
    public ThreadSearchCorrectionDto? Correction { get; set; }

    /// <summary>Whether the query was literal (quotes, identifiers, paths, error words): every part had to match.</summary>
    public bool Literal { get; set; }

    /// <summary>Whether words beyond the limit were left out of the search.</summary>
    public bool Truncated { get; set; }
}

/// <summary>A message of one conversation that contains the searched text (<c>GET chat/threads/{id}/search</c>).</summary>
public class ThreadFindHitDto
{
    /// <summary>The message.</summary>
    public Guid MessageId { get; set; }

    /// <summary>Its <c>order</c> in the conversation: page the transcript back to it with <c>beforeOrder</c>.</summary>
    public int Order { get; set; }

    /// <summary>How many times the text occurs in it (its text and its tool calls' text, case-insensitive).</summary>
    public int Count { get; set; }
}

/// <summary>Where a text occurs in one conversation, oldest message first.</summary>
public class ThreadFindResultDto
{
    /// <summary>Occurrences in all the messages returned.</summary>
    public int Total { get; set; }

    /// <summary>
    /// False when the search stopped before the end (more matching messages than it reads): the client says it could
    /// not search the whole history.
    /// </summary>
    public bool Complete { get; set; } = true;

    /// <summary>The matching messages, by <see cref="ThreadFindHitDto.Order"/>.</summary>
    public List<ThreadFindHitDto> Hits { get; set; } = [];
}
