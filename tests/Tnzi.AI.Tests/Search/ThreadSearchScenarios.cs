
namespace Tnzi.AI.Tests.Search;

/// <summary>
/// The search behaviours every database must show. <see cref="SqliteThreadSearchTests"/> runs them on SQLite (the
/// in-memory ranking path); <see cref="PostgresThreadSearchTests"/> on PostgreSQL (vector, trigram and SQL ranking).
/// </summary>
public static class ThreadSearchScenarios
{
    private static readonly Guid Me = TestHelper.DefaultTestUserId;
    private static readonly Guid Someone = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    public static async Task IdentifierPartsFindCamelCaseSnakeCaseAndPaths(ThreadSearchFixture t)
    {
        var camel = await t.SeedThreadAsync(Me, "Loader", (MessageRole.Assistant, "Call parseConfig before starting the server."));
        var async = await t.SeedThreadAsync(Me, "Async", (MessageRole.User, "Why does ParseConfigAsync throw on empty files?"));
        var snake = await t.SeedThreadAsync(Me, "Python", (MessageRole.User, "see parse_config.py line 12"));
        await t.SeedThreadAsync(Me, "Unrelated", (MessageRole.User, "the weather is nice today"));

        var result = await t.SearchAsync("parse config");

        result.Literal.ShouldBeFalse();
        result.Items.Select(i => i.ThreadId).ShouldBe([camel, async, snake], ignoreOrder: true);
        result.Items.ShouldAllBe(i => i.MessageId != null && i.Snippet.Length > 0);
    }

    public static async Task IdentifierQueryIsLiteralAndFindsTheIdentifier(ThreadSearchFixture t)
    {
        var hit = await t.SeedThreadAsync(Me, "A", (MessageRole.User, "ParseConfigAsync fails with a timeout"));
        await t.SeedThreadAsync(Me, "B", (MessageRole.User, "parse the yaml and config the app"));

        var result = await t.SearchAsync("ParseConfigAsync");

        result.Literal.ShouldBeTrue();
        result.Items.Select(i => i.ThreadId).ShouldBe([hit]);
    }

    public static async Task LiteralQueryNeedsEveryPart(ThreadSearchFixture t)
    {
        var both = await t.SeedThreadAsync(Me, "A", (MessageRole.User, "TypeError thrown in render loop"));
        await t.SeedThreadAsync(Me, "B", (MessageRole.User, "TypeError somewhere else"));

        var result = await t.SearchAsync("TypeError render");

        result.Literal.ShouldBeTrue();
        result.Items.Select(i => i.ThreadId).ShouldBe([both]);
    }

    public static async Task MisspellingIsCorrectedWithANotice(ThreadSearchFixture t)
    {
        var first = await t.SeedThreadAsync(Me, "Setup", (MessageRole.User, "where is the config stored"));
        var second = await t.SeedThreadAsync(Me, "Deploy", (MessageRole.Assistant, "the config lives in appsettings.json"));
        await t.Maintenance.RefreshVocabularyAsync();

        var result = await t.SearchAsync("cofnig");

        result.Correction.ShouldNotBeNull();
        result.Correction.Original.ShouldBe("cofnig");
        result.Correction.Corrected.ShouldBe("config");
        result.Correction.Terms.ShouldHaveSingleItem().To.ShouldBe("config");
        result.Items.Select(i => i.ThreadId).ShouldBe([first, second], ignoreOrder: true);

        var exact = await t.SearchAsync("cofnig", exact: true);
        exact.Items.ShouldBeEmpty();
        exact.Correction.ShouldBeNull();
    }

    public static async Task CorrectionNeverRevealsSomeoneElsesWords(ThreadSearchFixture t)
    {
        await t.SeedThreadAsync(Someone, "Theirs", (MessageRole.User, "the kubernetes cluster"), (MessageRole.Assistant, "kubernetes is up"));
        await t.SeedThreadAsync(Someone, "Theirs too", (MessageRole.User, "kubernetes again"));
        await t.SeedThreadAsync(Me, "Mine", (MessageRole.User, "nothing about clusters"));
        await t.Maintenance.RefreshVocabularyAsync();

        var result = await t.SearchAsync("kubernetse");

        result.Items.ShouldBeEmpty();
        result.Correction.ShouldBeNull("a correction that only finds other people's texts would reveal their words");
    }

    public static async Task ChineseTwoCharacterWordMatchesTheText(ThreadSearchFixture t)
    {
        var hit = await t.SeedThreadAsync(Me, "Notes", (MessageRole.User, "帮我实现对话正文的全文搜索功能"));
        await t.SeedThreadAsync(Me, "Other", (MessageRole.User, "今天天气不错"));

        var result = await t.SearchAsync("搜索");

        var item = result.Items.ShouldHaveSingleItem();
        item.ThreadId.ShouldBe(hit);
        item.Snippet.ShouldContain("搜索");
        item.Highlights.ShouldNotBeEmpty();
    }

    public static async Task OtherPeoplesThreadsNeverAppear(ThreadSearchFixture t)
    {
        var mine = await t.SeedThreadAsync(Me, "Mine", (MessageRole.User, "budget spreadsheet for march"));
        var theirs = await t.SeedThreadAsync(Someone, "budget spreadsheet", (MessageRole.User, "budget spreadsheet for march"));
        await t.SeedThreadAsync(Someone, "Secret", (MessageRole.User, "zebra crossing plans"));

        var mineResult = await t.SearchAsync("budget spreadsheet");
        mineResult.Items.Select(i => i.ThreadId).ShouldBe([mine]);

        (await t.SearchAsync("zebra")).Items.ShouldBeEmpty();
        (await t.SearchAsync("\"zebra crossing\"")).Items.ShouldBeEmpty();
        (await t.SearchAsync("zebra", scope: ThreadSearchScope.All)).Items.ShouldBeEmpty();

        var theirResult = await t.SearchAsync("budget spreadsheet", user: Someone);
        theirResult.Items.Select(i => i.ThreadId).ShouldBe([theirs]);

        var find = await t.Search.FindInThreadAsync(theirs, "budget", Me);
        find.Succeeded.ShouldBeFalse();
        find.Code.ShouldBe(404);
    }

    public static async Task UnlistedThreadsAreNotSearched(ThreadSearchFixture t)
    {
        await t.SeedThreadAsync(Me, "Hidden", ThreadListing.Never, (MessageRole.User, "quarterly forecast", null));
        (await t.SearchAsync("forecast")).Items.ShouldBeEmpty();
    }

    public static async Task ToolOutputIsSearchedOnlyWhenAsked(ThreadSearchFixture t)
    {
        var thread = await t.SeedThreadAsync(Me, "Build", ThreadListing.Listed,
            (MessageRole.User, "run the build", null),
            (MessageRole.Assistant, "Done.", ThreadSearchFixture.ToolCall("Bash", "dotnet build", "error CS0103: name 'frobnicate' does not exist")));

        (await t.SearchAsync("frobnicate")).Items.ShouldBeEmpty();

        var all = await t.SearchAsync("frobnicate", scope: ThreadSearchScope.All);
        var item = all.Items.ShouldHaveSingleItem();
        item.ThreadId.ShouldBe(thread);
        item.Snippet.ShouldContain("frobnicate");
    }

    public static async Task TitleOnlyMatchesAreFound(ThreadSearchFixture t)
    {
        var titled = await t.SeedThreadAsync(Me, "Invoice reminders", (MessageRole.User, "hello"));

        var item = (await t.SearchAsync("invoice")).Items.ShouldHaveSingleItem();
        item.ThreadId.ShouldBe(titled);
        item.TitleMatched.ShouldBeTrue();
        item.MessageId.ShouldBeNull();
    }

    public static async Task PagesAreStableAndComplete(ThreadSearchFixture t)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 7; i++)
        {
            // Equal content: equal scores, so the order rests on the tie-breaks
            ids.Add(await t.SeedThreadAsync(Me, $"T{i}", (MessageRole.User, "the release checklist")));
        }

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await t.SearchAsync("checklist", limit: 3, cursor: cursor);
            seen.AddRange(page.Items.Select(i => i.ThreadId));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        pages.ShouldBe(3);
        seen.ShouldBe(seen.Distinct());
        seen.ShouldBe(ids.AsEnumerable().Reverse(), "equal scores list the most recently active conversation first");
    }

    public static async Task InvalidCursorIsRefused(ThreadSearchFixture t)
    {
        var result = await t.Search.SearchAsync(new ThreadSearchQueryDto { Query = "x", Cursor = "not-a-cursor" }, Me);
        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(400);
    }

    public static async Task FindInThreadCountsEveryStoredMessage(ThreadSearchFixture t)
    {
        var messages = Enumerable.Range(1, 500)
            .Select(i => (MessageRole.User, i == 3 ? "the Needle is here, and a needle there" : i == 480 ? "one more NEEDLE" : $"message {i}", (string?)null))
            .ToArray();
        var thread = await t.SeedThreadAsync(Me, "Long", ThreadListing.Listed, messages);

        var result = await t.Search.FindInThreadAsync(thread, "needle", Me);

        result.Succeeded.ShouldBeTrue();
        result.Data!.Complete.ShouldBeTrue();
        result.Data.Total.ShouldBe(3);
        result.Data.Hits.Select(h => (h.Order, h.Count)).ShouldBe([(3, 2), (480, 1)]);
    }

    public static async Task FindInThreadSaysWhenItStoppedEarly(ThreadSearchFixture t)
    {
        t.SearchOptions.FindMaxMessages = 2;
        var thread = await t.SeedThreadAsync(Me, "Many", (MessageRole.User, "apple"), (MessageRole.User, "apple"), (MessageRole.User, "apple"));

        var result = await t.Search.FindInThreadAsync(thread, "apple", Me);

        result.Data!.Complete.ShouldBeFalse();
        result.Data.Hits.Count.ShouldBe(2);
    }

    public static async Task FindInThreadCountsToolTextButNotItsIdentifierWords(ThreadSearchFixture t)
    {
        var thread = await t.SeedThreadAsync(Me, "Tools", ThreadListing.Listed,
            (MessageRole.Assistant, "ok", ThreadSearchFixture.ToolCall("Read", "src/parse_config.py", "def parse_config(): pass")));

        var result = await t.Search.FindInThreadAsync(thread, "config", Me);

        // Twice in what the tool call said (path and function); the appended identifier words do not count
        result.Data!.Hits.ShouldHaveSingleItem().Count.ShouldBe(2);
    }

    public static async Task BackfillDerivesColumnsOfOlderMessages(ThreadSearchFixture t)
    {
        var thread = await t.SeedThreadAsync(Me, "Old", (MessageRole.User, "LoadUserProfile is slow"));
        await t.Db.Set<AgentThreadMessage>().Where(m => m.ThreadId == thread)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.SearchIdentifiers, (string?)null)
                .SetProperty(m => m.SearchCjk, (string?)null).SetProperty(m => m.SearchToolText, (string?)null));

        (await t.Maintenance.BackfillAsync(100)).ShouldBe(1);
        (await t.Maintenance.BackfillAsync(100)).ShouldBe(0);

        (await t.SearchAsync("user profile")).Items.ShouldHaveSingleItem().ThreadId.ShouldBe(thread);
    }
}
