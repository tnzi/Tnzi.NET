namespace Tnzi.AI.Options;

/// <summary>
/// Conversation search (<c>POST threads/search</c>, <c>GET chat/threads/{id}/search</c>) and its maintenance, bound
/// to <c>AI:Search</c>.
/// </summary>
[ConfigSection("AI:Search")]
public class ThreadSearchOptions
{
    /// <summary>Longest query read, in characters; the rest is ignored. Default 200.</summary>
    public int MaxQueryLength { get; set; } = 200;

    /// <summary>Most words (clauses) of a query searched; later ones are left out. Default 8.</summary>
    public int MaxQueryTerms { get; set; } = 8;

    /// <summary>Whether a query that finds nothing is retried with spelling corrections from the vocabulary. Default true.</summary>
    public bool SpellingCorrection { get; set; } = true;

    /// <summary>Lowest similarity (1 - edit distance / length) a correction needs. Default 0.8.</summary>
    public double SpellingMinSimilarity { get; set; } = SearchSpelling.DefaultMinSimilarity;

    /// <summary>Fewest stored messages a correction must appear in. Default 2.</summary>
    public int SpellingMinDocumentCount { get; set; } = SearchSpelling.DefaultMinDocumentCount;

    /// <summary>
    /// How often the maintenance pass runs: it rebuilds the spelling vocabulary and derives the search columns of
    /// messages written before search existed. Default one day. <c>00:00:00</c> turns it off.
    /// </summary>
    public TimeSpan MaintenanceInterval { get; set; } = TimeSpan.FromDays(1);

    /// <summary>Delay before the first maintenance pass after start-up. Default one minute.</summary>
    public TimeSpan MaintenanceStartDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Most matching messages ranked by a search over conversations on PostgreSQL: matching uses the indexes alone,
    /// ranking reads each message's search vectors, so a very common word ranks its most recent matches only.
    /// Default 2000.
    /// </summary>
    public int MaxRankedMessages { get; set; } = 2000;

    /// <summary>
    /// Most matching messages a search in one conversation reads before it answers <c>complete: false</c>.
    /// Default 2000.
    /// </summary>
    public int FindMaxMessages { get; set; } = 2000;

    /// <summary>
    /// Most messages a search over conversations ranks on databases other than PostgreSQL (which rank in the
    /// database). Default 5000.
    /// </summary>
    public int FallbackMaxCandidates { get; set; } = 5000;
}

/// <summary>Validates <see cref="ThreadSearchOptions"/>.</summary>
public class ThreadSearchOptionsValidator : OptionsValidatorBase<ThreadSearchOptions>
{
    protected override void ValidateOptions(ThreadSearchOptions options, List<string> errors)
    {
        if (options.MaxQueryLength is < 10 or > 1000)
        {
            errors.Add("MaxQueryLength must be between 10 and 1000");
        }

        if (options.MaxQueryTerms is < 1 or > 32)
        {
            errors.Add("MaxQueryTerms must be between 1 and 32");
        }

        if (options.SpellingMinSimilarity is <= 0 or > 1)
        {
            errors.Add("SpellingMinSimilarity must be greater than 0 and at most 1");
        }

        if (options.SpellingMinDocumentCount < 1)
        {
            errors.Add("SpellingMinDocumentCount must be at least 1");
        }

        if (options.MaintenanceInterval < TimeSpan.Zero || options.MaintenanceStartDelay < TimeSpan.Zero)
        {
            errors.Add("MaintenanceInterval and MaintenanceStartDelay must not be negative");
        }

        if (options.MaxRankedMessages is < 1 or > 1_000_000)
        {
            errors.Add("MaxRankedMessages must be between 1 and 1000000");
        }

        if (options.FindMaxMessages is < 1 or > 100_000)
        {
            errors.Add("FindMaxMessages must be between 1 and 100000");
        }

        if (options.FallbackMaxCandidates is < 1 or > 1_000_000)
        {
            errors.Add("FallbackMaxCandidates must be between 1 and 1000000");
        }
    }
}
