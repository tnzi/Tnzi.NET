using System.Text.RegularExpressions;
using Moq;
using Tnzi.Finance.Documents.Metadata;

namespace Tnzi.Finance.Tests;

/// <summary>
/// 支票上出票方 logo 的画法：原色（默认）或黑色剪影
/// </summary>
/// <remarks>
/// 锁三件事：①配置 → 出票方信息（<see cref="CheckIssuerResolver"/>）；②每份出厂模板都按它画 logo，
/// 剪影的样式真的在样式表里；③默认原色，不配置的部署印出来与以前逐字相同。
/// 预览与打印出自同一份 HTML，故只验 HTML。
/// </remarks>
public class CheckLogoToneTests
{
    private const string LogoDataUri = "data:image/png;base64,iVBORw0KGgo=";

    public static TheoryData<string> BuiltInTemplateNames()
    {
        var data = new TheoryData<string>();
        foreach (var builtIn in BuiltInCheckTemplates.All)
            data.Add(builtIn.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(BuiltInTemplateNames))]
    public async Task Silhouette_DrawsTheLogoBlack(string templateName)
    {
        var html = await CheckTemplateHarness.RenderByTemplateNameAsync(templateName, BuildRequest(templateName, CheckLogoTone.Silhouette));

        LogoTags(html).ShouldNotBeEmpty();
        LogoTags(html).ShouldAllBe(tag => tag.Contains("logo-silhouette"));
        Regex.IsMatch(html, @"^\.issuer-logo\.logo-silhouette\s*\{[^}]*filter:\s*brightness\(0\)", RegexOptions.Multiline)
            .ShouldBeTrue($"'{templateName}' marks the logo but its stylesheet does not turn it black.");
    }

    [Theory]
    [MemberData(nameof(BuiltInTemplateNames))]
    public async Task AsUploaded_LeavesTheLogoInItsColours(string templateName)
    {
        var html = await CheckTemplateHarness.RenderByTemplateNameAsync(templateName, BuildRequest(templateName, CheckLogoTone.AsUploaded));

        LogoTags(html).ShouldNotBeEmpty();
        LogoTags(html).ShouldAllBe(tag => !tag.Contains("logo-silhouette"));
    }

    [Fact]
    public void IssuerInfo_DefaultsToAsUploaded()
    {
        new CheckIssuerInfo().LogoTone.ShouldBe(CheckLogoTone.AsUploaded);
        new FinanceCheckOptions().CheckLogoTone.ShouldBe(CheckLogoTone.AsUploaded);
    }

    [Theory]
    [InlineData(CheckLogoTone.AsUploaded)]
    [InlineData(CheckLogoTone.Silhouette)]
    public void Resolver_CarriesTheConfiguredTone(CheckLogoTone tone)
    {
        var resolver = new CheckIssuerResolver(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["System:LogoUrl"] = LogoDataUri }).Build(),
            FinanceOptionsSnapshot(),
            CheckOptionsSnapshot(new FinanceCheckOptions { CheckLogoTone = tone }));

        var issuer = resolver.Resolve();

        issuer.LogoUrl.ShouldBe(LogoDataUri);
        issuer.LogoTone.ShouldBe(tone);
    }

    [Fact]
    public void Resolver_WithoutCheckOptions_KeepsTheUploadedColours()
    {
        var resolver = new CheckIssuerResolver(new ConfigurationBuilder().Build(), FinanceOptionsSnapshot());

        resolver.Resolve().LogoTone.ShouldBe(CheckLogoTone.AsUploaded);
    }

    [Fact]
    public void Validator_RejectsAnUndefinedTone()
    {
        new FinanceCheckOptionsValidator()
            .Validate(null, new FinanceCheckOptions { CheckLogoTone = (CheckLogoTone)99 })
            .Failed.ShouldBeTrue();
    }

    private static List<string> LogoTags(string html)
        => Regex.Matches(html, @"<img\b[^>]*\bissuer-logo\b[^>]*>").Select(m => m.Value).ToList();

    private static IOptionsSnapshot<FinanceOptions> FinanceOptionsSnapshot()
    {
        var snapshot = new Mock<IOptionsSnapshot<FinanceOptions>>();
        snapshot.SetupGet(o => o.Value).Returns(new FinanceOptions());
        return snapshot.Object;
    }

    private static IOptionsSnapshot<FinanceCheckOptions> CheckOptionsSnapshot(FinanceCheckOptions options)
    {
        var snapshot = new Mock<IOptionsSnapshot<FinanceCheckOptions>>();
        snapshot.SetupGet(o => o.Value).Returns(options);
        return snapshot.Object;
    }

    private static CheckRenderRequest BuildRequest(string templateName, CheckLogoTone tone) => new()
    {
        TemplateName = templateName,
        StockType = CheckStockType.Blank,
        Scheme = BankNumberScheme.CaEft,
        BankName = "Royal Bank of Canada",
        AccountName = "Operating account",
        InstitutionNumber = "003",
        TransitNumber = "12345",
        AccountNumberPlain = "000123456",
        Issuer = new CheckIssuerInfo
        {
            Name = "Acme Legal Services",
            AddressLines = new List<string> { "Bay Street 100", "Toronto ON M5J 2T3" },
            LogoUrl = LogoDataUri,
            LogoTone = tone
        },
        Checks =
        [
            new CheckRenderItem
            {
                CheckNumber = 1001,
                PayeeName = "Northwind Supplies",
                Amount = 75m,
                Currency = "CAD",
                AmountInWords = "Seventy-Five and 00/100 Dollars",
                IssueDate = new DateTime(2026, 7, 23, 0, 0, 0, DateTimeKind.Utc)
            }
        ]
    };
}
