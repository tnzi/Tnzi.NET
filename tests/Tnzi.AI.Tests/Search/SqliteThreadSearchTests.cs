namespace Tnzi.AI.Tests.Search;

/// <summary>Conversation search on SQLite: the in-memory ranking path databases without PostgreSQL text search take.</summary>
public class SqliteThreadSearchTests : ThreadSearchFixture
{
    [Fact]
    public Task IdentifierPartsFindCamelCaseSnakeCaseAndPaths() => ThreadSearchScenarios.IdentifierPartsFindCamelCaseSnakeCaseAndPaths(this);

    [Fact]
    public Task IdentifierQueryIsLiteralAndFindsTheIdentifier() => ThreadSearchScenarios.IdentifierQueryIsLiteralAndFindsTheIdentifier(this);

    [Fact]
    public Task LiteralQueryNeedsEveryPart() => ThreadSearchScenarios.LiteralQueryNeedsEveryPart(this);

    [Fact]
    public Task MisspellingIsCorrectedWithANotice() => ThreadSearchScenarios.MisspellingIsCorrectedWithANotice(this);

    [Fact]
    public Task CorrectionNeverRevealsSomeoneElsesWords() => ThreadSearchScenarios.CorrectionNeverRevealsSomeoneElsesWords(this);

    [Fact]
    public Task ChineseTwoCharacterWordMatchesTheText() => ThreadSearchScenarios.ChineseTwoCharacterWordMatchesTheText(this);

    [Fact]
    public Task OtherPeoplesThreadsNeverAppear() => ThreadSearchScenarios.OtherPeoplesThreadsNeverAppear(this);

    [Fact]
    public Task UnlistedThreadsAreNotSearched() => ThreadSearchScenarios.UnlistedThreadsAreNotSearched(this);

    [Fact]
    public Task ToolOutputIsSearchedOnlyWhenAsked() => ThreadSearchScenarios.ToolOutputIsSearchedOnlyWhenAsked(this);

    [Fact]
    public Task TitleOnlyMatchesAreFound() => ThreadSearchScenarios.TitleOnlyMatchesAreFound(this);

    [Fact]
    public Task PagesAreStableAndComplete() => ThreadSearchScenarios.PagesAreStableAndComplete(this);

    [Fact]
    public Task InvalidCursorIsRefused() => ThreadSearchScenarios.InvalidCursorIsRefused(this);

    [Fact]
    public Task FindInThreadCountsEveryStoredMessage() => ThreadSearchScenarios.FindInThreadCountsEveryStoredMessage(this);

    [Fact]
    public Task FindInThreadSaysWhenItStoppedEarly() => ThreadSearchScenarios.FindInThreadSaysWhenItStoppedEarly(this);

    [Fact]
    public Task FindInThreadCountsToolTextButNotItsIdentifierWords() => ThreadSearchScenarios.FindInThreadCountsToolTextButNotItsIdentifierWords(this);

    [Fact]
    public Task BackfillDerivesColumnsOfOlderMessages() => ThreadSearchScenarios.BackfillDerivesColumnsOfOlderMessages(this);
}
