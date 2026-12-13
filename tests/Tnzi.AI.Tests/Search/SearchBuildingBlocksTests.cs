namespace Tnzi.AI.Tests.Search;

/// <summary>The store-independent search pieces: identifier splitting, query planning, cursors, spelling, snippets.</summary>
public class SearchBuildingBlocksTests
{
    // ── Identifiers ──

    [Theory]
    [InlineData("parseConfig", new[] { "parse", "config" })]
    [InlineData("ParseConfigAsync", new[] { "parse", "config", "async" })]
    [InlineData("parse_config.py", new[] { "parse", "config", "py" })]
    [InlineData("MAX_RETRY_COUNT", new[] { "max", "retry", "count" })]
    [InlineData("HTTPServerError", new[] { "http", "server", "error" })]
    [InlineData("src/Tnzi.AI/Search", new[] { "src", "tnzi", "ai", "search" })]
    [InlineData("utf8Decoder", new[] { "utf", "8", "decoder" })]
    public void SplitTokenBreaksIdentifiersIntoLowercaseWords(string token, string[] expected)
    {
        SearchIdentifiers.SplitToken(token).ShouldBe(expected);
    }

    [Fact]
    public void PlainWordsAreNotIdentifiers()
    {
        SearchIdentifiers.IsIdentifier("config").ShouldBeFalse();
        SearchIdentifiers.IsIdentifier("Config").ShouldBeFalse();
        SearchIdentifiers.IsIdentifier("parseConfig").ShouldBeTrue();
        SearchIdentifiers.HasInnerCaseChange("parseConfig").ShouldBeTrue();
        SearchIdentifiers.HasInnerCaseChange("Parse").ShouldBeFalse();
    }

    [Fact]
    public void ExtractListsEachIdentifierOnceWithItsParts()
    {
        var text = SearchIdentifiers.Extract("Call parseConfig, then parseConfig again and read MAX_RETRY_COUNT.");

        text.ShouldContain("parse config");
        text.ShouldContain("max retry count");
        text.Split("parse config").Length.ShouldBe(2);
        SearchIdentifiers.Extract("just plain words").ShouldBeEmpty();
        SearchIdentifiers.Extract(null).ShouldBeEmpty();
    }

    [Fact]
    public void ExtractRespectsTheLengthCap()
    {
        var text = string.Join(' ', Enumerable.Range(0, 2000).Select(i => $"someIdentifier{i}Value"));
        SearchIdentifiers.Extract(text, 500).Length.ShouldBeLessThanOrEqualTo(500);
    }

    // ── Query planning ──

    [Fact]
    public void NaturalWordsAreAnyTermsWithoutStopWords()
    {
        var plan = SearchQueryPlanner.Plan("how to parse the config");

        plan.Kind.ShouldBe(SearchQueryKind.AnyTerms);
        plan.Clauses.Select(c => c.Text).ShouldBe(["parse", "config"]);
    }

    [Fact]
    public void OnlyStopWordsAreKept()
    {
        var plan = SearchQueryPlanner.Plan("the of");

        plan.IsEmpty.ShouldBeFalse();
        plan.Clauses.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("parseConfig")]
    [InlineData("parse_config.py")]
    [InlineData("src/app")]
    [InlineData("\"parse config\"")]
    [InlineData("NullReferenceException")]
    [InlineData("#123")]
    [InlineData("error loading file")]
    public void CodeLikeQueriesAreLiteral(string query)
    {
        SearchQueryPlanner.Plan(query).Kind.ShouldBe(SearchQueryKind.Literal);
    }

    [Fact]
    public void QuotedPhraseIsOneClauseAndSmartQuotesWork()
    {
        var plan = SearchQueryPlanner.Plan("“parse config” loader");

        plan.Kind.ShouldBe(SearchQueryKind.Literal);
        plan.Clauses[0].ShouldSatisfyAllConditions(
            c => c.Text.ShouldBe("parse config"),
            c => c.IsPhrase.ShouldBeTrue());
        plan.Clauses[1].Text.ShouldBe("loader");
    }

    [Fact]
    public void UnclosedQuoteRunsToTheEnd()
    {
        var plan = SearchQueryPlanner.Plan("\"parse config");

        plan.Clauses.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            c => c.Text.ShouldBe("parse config"),
            c => c.IsPhrase.ShouldBeTrue());
    }

    [Fact]
    public void CjkRunsAreSeparatedFromLatinWords()
    {
        var plan = SearchQueryPlanner.Plan("数据库migration迁移");

        plan.Clauses.Select(c => (c.Text, c.IsCjk)).ShouldBe([("数据库", true), ("migration", false), ("迁移", true)]);
        plan.HasCjk.ShouldBeTrue();
        plan.HasVectorClauses.ShouldBeTrue();
    }

    [Fact]
    public void ClausesAreCappedAndDuplicatesDropped()
    {
        var plan = SearchQueryPlanner.Plan("alpha beta alpha gamma delta epsilon", new SearchQueryPlannerOptions { MaxClauses = 3 });

        plan.Clauses.Select(c => c.Text).ShouldBe(["alpha", "beta", "gamma"]);
        plan.Truncated.ShouldBeTrue();
    }

    [Fact]
    public void QueryLengthIsCapped()
    {
        var plan = SearchQueryPlanner.Plan(new string('a', 500), new SearchQueryPlannerOptions { MaxQueryLength = 50 });

        plan.Normalized.Length.ShouldBe(50);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("?!,.")]
    public void BlankOrPunctuationIsEmpty(string? query)
    {
        SearchQueryPlanner.Plan(query).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void HighlightTermsIncludeIdentifierWordsLongestFirst()
    {
        var terms = SearchQueryPlanner.Plan("parseConfig").HighlightTerms();

        terms[0].ShouldBe("parseconfig");
        terms.ShouldContain("parse");
        terms.ShouldContain("config");
    }

    [Fact]
    public void WithReplacedWordsReplacesOnlyPlainWords()
    {
        var plan = SearchQueryPlanner.Plan("cofnig loader").WithReplacedWords(new Dictionary<string, string> { ["cofnig"] = "config" });

        plan.Clauses.Select(c => c.Text).ShouldBe(["config", "loader"]);
        plan.Normalized.ShouldBe("config loader");
    }

    // ── CJK ──

    [Fact]
    public void CjkBigramsCoverEachRunAndItsLastCharacter()
    {
        SearchCjk.Extract("请做数据库迁移。好").ShouldBe("请做 做数 数据 据库 库迁 迁移 移 好");
        SearchCjk.Extract("no cjk here").ShouldBeEmpty();
    }

    [Fact]
    public void CjkQueryBigrams()
    {
        SearchCjk.QueryBigrams("迁移").ShouldBe(["迁移"]);
        SearchCjk.QueryBigrams("数据库").ShouldBe(["数据", "据库"]);
        SearchCjk.QueryBigrams("库").ShouldBe(["库"]);
    }

    // ── Cursor ──

    [Fact]
    public void CursorRoundTripsAndRejectsGarbage()
    {
        var cursor = new SearchCursor(1.234567m, new DateTime(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc), Guid.NewGuid());

        SearchCursor.TryDecode(cursor.Encode(), out var decoded).ShouldBeTrue();
        decoded.ShouldBe(cursor);
        SearchCursor.TryDecode("not-a-cursor", out _).ShouldBeFalse();
        SearchCursor.TryDecode(null, out _).ShouldBeFalse();
    }

    [Fact]
    public void CursorOrdersByScoreThenTimeThenId()
    {
        var id = new Guid("00000000-0000-0000-0000-000000000005");
        var time = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var cursor = new SearchCursor(1m, time, id);

        cursor.IsBefore(0.5m, time, id).ShouldBeTrue();
        cursor.IsBefore(2m, time, id).ShouldBeFalse();
        cursor.IsBefore(1m, time.AddMinutes(-1), id).ShouldBeTrue();
        cursor.IsBefore(1m, time, new Guid("00000000-0000-0000-0000-000000000004")).ShouldBeTrue();
        cursor.IsBefore(1m, time, id).ShouldBeFalse();
    }

    // ── Spelling ──

    [Fact]
    public void TranspositionCountsAsOneEdit()
    {
        SearchSpelling.OptimalStringAlignmentDistance("cofnig", "config").ShouldBe(1);
        SearchSpelling.Similarity("cofnig", "config").ShouldBeGreaterThanOrEqualTo(0.8);
        SearchSpelling.Similarity("cat", "dog").ShouldBeLessThan(0.5);
    }

    [Fact]
    public void ChooseNeedsSimilarityAndEnoughDocuments()
    {
        SearchCandidate("cofnig", ("config", 5), ("confit", 9))!.To.ShouldBe("config");
        SearchCandidate("cofnig", ("config", 1)).ShouldBeNull();
        SearchCandidate("cofnig", ("cofnig", 5)).ShouldBeNull();
        SearchCandidate("xyzzyq", ("config", 5)).ShouldBeNull();
    }

    [Theory]
    [InlineData("abc", false)]
    [InlineData("config", true)]
    [InlineData("parse_config", false)]
    public void OnlyPlainWordsOfTheRightLengthAreCorrectable(string word, bool expected)
    {
        SearchSpelling.IsCorrectable(word).ShouldBe(expected);
    }

    private static SearchSpellingCorrection? SearchCandidate(string word, params (string Term, int Count)[] candidates) =>
        SearchSpelling.Choose(word, candidates.Select(c => new SearchSpellingCandidate(c.Term, c.Count)).ToList(),
            SearchSpelling.DefaultMinSimilarity, SearchSpelling.DefaultMinDocumentCount);

    // ── Snippets and in-memory matching ──

    [Fact]
    public void SnippetCentresOnTheFirstHitAndMarksEveryTerm()
    {
        var text = new string('x', 300) + " the parse step reads config and config again " + new string('y', 300);

        var snippet = SearchSnippet.Build(text, ["config", "parse"], 40);

        snippet.Text.ShouldContain("parse step reads config");
        snippet.Text.Length.ShouldBeLessThan(text.Length);
        snippet.Highlights.Count.ShouldBe(3);
        foreach (var h in snippet.Highlights)
        {
            var word = snippet.Text.Substring(h.Start, h.Length);
            (word == "config" || word == "parse").ShouldBeTrue();
        }
    }

    [Fact]
    public void CountOccurrencesIsCaseInsensitive()
    {
        SearchSnippet.CountOccurrences("Config, config and CONFIG", "config").ShouldBe(3);
        SearchSnippet.CountOccurrences(null, "config").ShouldBe(0);
    }

    [Fact]
    public void CountWordRespectsWordBoundariesForLatinOnly()
    {
        SearchTextMatcher.CountWord("config reconfigure config", "config").ShouldBe(2);
        SearchTextMatcher.CountWord("请做数据库迁移", "迁移").ShouldBe(1);
    }

    [Fact]
    public void MatcherScoresWeightedFieldsAndRequiresEveryClauseWhenLiteral()
    {
        var anyTerms = SearchQueryPlanner.Plan("parse loader");
        var user = new SearchTextField("please parse it", 1.0);
        var assistant = new SearchTextField("please parse it", 0.4);

        SearchTextMatcher.Score(anyTerms, [user]).ShouldBeGreaterThan(SearchTextMatcher.Score(anyTerms, [assistant]));

        var literal = SearchQueryPlanner.Plan("\"parse\" loader");
        SearchTextMatcher.Score(literal, [user]).ShouldBe(0);
        SearchTextMatcher.Score(literal, [new SearchTextField("parse the loader", 1.0)]).ShouldBeGreaterThan(0);
    }

    [Fact]
    public void IdentifierClauseMatchesThroughTheIdentifierField()
    {
        var plan = SearchQueryPlanner.Plan("parse config");
        var fields = new[]
        {
            new SearchTextField("I changed parseConfig", 1.0),
            new SearchTextField(SearchIdentifiers.Extract("I changed parseConfig"), 0.1, IsIdentifiers: true)
        };

        SearchTextMatcher.Score(plan, fields).ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ConversationScoreRewardsMoreMatchesAndPenalisesLength()
    {
        var one = SearchTextMatcher.ConversationScore(1.0, 1, 10);
        SearchTextMatcher.ConversationScore(1.0, 5, 10).ShouldBeGreaterThan(one);
        SearchTextMatcher.ConversationScore(1.0, 1, 1000).ShouldBeLessThan(one);
    }

    // ── Message search text ──

    [Fact]
    public void ToolTextReadsNameInputResultAndErrorThenAppendsIdentifiersAfterTheSeparator()
    {
        var json = JsonSerializer.Serialize(new[]
        {
            new
            {
                id = "1",
                name = "read_file",
                input = new { path = "src/parseConfig.ts" },
                result = new[] { new { type = "text", text = "export function loadSettings() {}" } },
                error = "permission denied 权限"
            }
        });

        var text = ThreadMessageSearchText.ToolText(json);
        var body = ThreadMessageSearchText.ToolTextBody(text);

        body.ShouldContain("read_file");
        body.ShouldContain("src/parseConfig.ts");
        body.ShouldContain("loadSettings");
        body.ShouldContain("permission denied");
        body.ShouldNotContain("parse config");
        text.ShouldContain(ThreadMessageSearchText.ToolTextSeparator);
        text[text.IndexOf(ThreadMessageSearchText.ToolTextSeparator)..].ShouldContain("parse config");
        text[text.IndexOf(ThreadMessageSearchText.ToolTextSeparator)..].ShouldContain("权限");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"x\":1}")]
    public void ToolTextOfNothingOrBadJsonIsEmpty(string? json)
    {
        ThreadMessageSearchText.ToolText(json).ShouldBeEmpty();
    }

    [Fact]
    public void ForDerivesIdentifiersAndBigramsFromTheContent()
    {
        var text = ThreadMessageSearchText.For("修改 parseConfig", null);

        text.Identifiers.ShouldContain("parse config");
        text.Cjk.ShouldBe("修改 改");
        text.ToolText.ShouldBeEmpty();
    }

    // ── PostgreSQL SQL ──

    [Fact]
    public void PostgresBuildParameterisesEveryClause()
    {
        var plan = SearchQueryPlanner.Plan("parse config 迁移");
        var sql = PostgresTextSearch.Build(plan, new PostgresTextSearchTarget { Vectors = ["m.\"SearchVector\""], CjkInVectors = true });

        sql.Match.ShouldContain("@@");
        sql.Match.ShouldNotContain("parse");
        sql.Match.ShouldNotContain("迁移");
        sql.Parameters.Select(p => p.Value).ShouldContain("迁移");
        sql.Rank.ShouldContain("ts_rank_cd");
    }

    [Fact]
    public void PostgresBuildUsesSubstringColumnsForCjkWhenNotInTheVectors()
    {
        var plan = SearchQueryPlanner.Plan("迁移");
        var sql = PostgresTextSearch.Build(plan, new PostgresTextSearchTarget
        {
            Vectors = ["t.\"V\""],
            SubstringColumns = [new PostgresSubstringColumn("t.\"Body\"")]
        });

        sql.Match.ShouldContain("LIKE");
        sql.Parameters.Select(p => p.Value).ShouldContain("%迁移%");
    }

    [Fact]
    public void ContainsPatternEscapesLikeWildcards()
    {
        PostgresTextSearch.ContainsPattern("50%_off\\").ShouldBe("%50\\%\\_off\\\\%");
    }

    [Fact]
    public void WeightedVectorSqlCapsAndWeighsEachSource()
    {
        var sql = PostgresTextSearch.WeightedVectorSql([new PostgresVectorSource("\"Content\"", 'A', 1000), new PostgresVectorSource("\"Other\"", 'C')]);

        sql.ShouldContain("setweight(to_tsvector('simple'::regconfig, left(coalesce(\"Content\", ''), 1000)), 'A')");
        sql.ShouldContain("'C'");
        sql.ShouldContain("||");
    }
}
