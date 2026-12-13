
namespace Tnzi.AI.Tests.Search;

/// <summary>Conversation search on PostgreSQL: weighted vectors with CJK bigrams and ranking in SQL. Runs when TNZI_TEST_POSTGRES is set.</summary>
public class PostgresThreadSearchTests : PostgresThreadSearchFixture
{
    [PostgreSqlFact]
    public Task IdentifierPartsFindCamelCaseSnakeCaseAndPaths() => ThreadSearchScenarios.IdentifierPartsFindCamelCaseSnakeCaseAndPaths(this);

    [PostgreSqlFact]
    public Task IdentifierQueryIsLiteralAndFindsTheIdentifier() => ThreadSearchScenarios.IdentifierQueryIsLiteralAndFindsTheIdentifier(this);

    [PostgreSqlFact]
    public Task LiteralQueryNeedsEveryPart() => ThreadSearchScenarios.LiteralQueryNeedsEveryPart(this);

    [PostgreSqlFact]
    public Task MisspellingIsCorrectedWithANotice() => ThreadSearchScenarios.MisspellingIsCorrectedWithANotice(this);

    [PostgreSqlFact]
    public Task CorrectionNeverRevealsSomeoneElsesWords() => ThreadSearchScenarios.CorrectionNeverRevealsSomeoneElsesWords(this);

    [PostgreSqlFact]
    public Task ChineseTwoCharacterWordMatchesTheText() => ThreadSearchScenarios.ChineseTwoCharacterWordMatchesTheText(this);

    [PostgreSqlFact]
    public Task OtherPeoplesThreadsNeverAppear() => ThreadSearchScenarios.OtherPeoplesThreadsNeverAppear(this);

    [PostgreSqlFact]
    public Task UnlistedThreadsAreNotSearched() => ThreadSearchScenarios.UnlistedThreadsAreNotSearched(this);

    [PostgreSqlFact]
    public Task ToolOutputIsSearchedOnlyWhenAsked() => ThreadSearchScenarios.ToolOutputIsSearchedOnlyWhenAsked(this);

    [PostgreSqlFact]
    public Task TitleOnlyMatchesAreFound() => ThreadSearchScenarios.TitleOnlyMatchesAreFound(this);

    [PostgreSqlFact]
    public Task PagesAreStableAndComplete() => ThreadSearchScenarios.PagesAreStableAndComplete(this);

    [PostgreSqlFact]
    public Task InvalidCursorIsRefused() => ThreadSearchScenarios.InvalidCursorIsRefused(this);

    [PostgreSqlFact]
    public Task FindInThreadCountsEveryStoredMessage() => ThreadSearchScenarios.FindInThreadCountsEveryStoredMessage(this);

    [PostgreSqlFact]
    public Task FindInThreadSaysWhenItStoppedEarly() => ThreadSearchScenarios.FindInThreadSaysWhenItStoppedEarly(this);

    [PostgreSqlFact]
    public Task FindInThreadCountsToolTextButNotItsIdentifierWords() => ThreadSearchScenarios.FindInThreadCountsToolTextButNotItsIdentifierWords(this);

    [PostgreSqlFact]
    public Task BackfillDerivesColumnsOfOlderMessages() => ThreadSearchScenarios.BackfillDerivesColumnsOfOlderMessages(this);

    [PostgreSqlFact]
    public async Task SchemaHasGeneratedVectorsAndTheirIndexes()
    {
        var columns = await Db.Database.SqlQueryRaw<string>(
            "SELECT column_name || ':' || data_type || ':' || is_generated AS \"Value\" FROM information_schema.columns " +
            "WHERE table_name = 'AI_AgentThreadMessage' AND column_name IN ('SearchVector', 'SearchToolVector')").ToListAsync();
        columns.OrderBy(c => c).ShouldBe(["SearchToolVector:tsvector:ALWAYS", "SearchVector:tsvector:ALWAYS"]);

        var indexes = await Db.Database.SqlQueryRaw<string>(
            "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE tablename IN ('AI_AgentThreadMessage', 'AI_SearchTerm')").ToListAsync();
        indexes.ShouldContain(i => i.Contains("USING gin (\"SearchVector\")"));
        indexes.ShouldContain(i => i.Contains("USING gin (\"SearchToolVector\")"));
        indexes.ShouldContain(i => i.Contains("(\"CreationTime\")"));
        indexes.ShouldContain(i => i.Contains("gin_trgm_ops"));
    }
}
