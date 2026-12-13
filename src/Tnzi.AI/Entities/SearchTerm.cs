namespace Tnzi.AI.Entities;

/// <summary>
/// A word of the conversation search vocabulary: a plain Latin word (4 to 40 letters) that stored texts contain, and
/// in how many of them. Spelling correction picks its suggestions from here.
/// </summary>
/// <remarks>
/// Rebuilt as a whole by the search maintenance pass (<see cref="Tnzi.AI.Search.ISearchVocabularySource"/>), daily by
/// default; never edited row by row. Shared by every user: a suggestion is only shown when the corrected search has
/// results the user may see, so the vocabulary never reveals what other people wrote.
/// </remarks>
public class SearchTerm : EntityBase<Guid>
{
    /// <summary>The word, lowercase.</summary>
    public string Term { get; set; } = string.Empty;

    /// <summary>How many stored texts contain it.</summary>
    public int DocumentCount { get; set; }

    /// <summary>When the vocabulary this row belongs to was built (UTC).</summary>
    public DateTime RefreshedTime { get; set; }
}
