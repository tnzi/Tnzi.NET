using System.Text.RegularExpressions;

namespace Tnzi.Finance.Tests;

/// <summary>
/// 票面收款人地址不压大写金额行；存根日期给人读；存根金额在小数点上对齐
/// </summary>
/// <remarks>
/// 缺陷来自一张真打出来的支票：收款人地址两行时第二行压在大写金额行上（三行时压进去 3mm）。
/// 那一带的上下邻居（收款人线、大写金额线）对着预印票纸上的线，一格都不能挪，
/// 所以地址块改为<b>声明高度、裁掉溢出</b>，地址各行在块里排成一段逗号分隔的文字。
/// <para>
/// ★ 门禁从样式表的毫米数算，与 <see cref="CheckCourtesyAmountClearanceTests"/> 同一路数：
/// 一个由内容撑开的块没有可计算的下边缘，「它离大写金额多远」在样式表里无从回答。
/// </para>
/// </remarks>
public class CheckPayeeAddressAndStubPresentationTests
{
    private const decimal MmPerPt = 25.4m / 72m;

    /// <summary>地址块与大写金额行之间至少留的纸（大写金额行自己的行距再给约 0.4mm）。</summary>
    private const decimal MinGapAboveLegalMm = 0.4m;

    /// <summary>地址排在收款人下方的版式（开窗信封版的地址在窗口块里，另有一条）。</summary>
    public static TheoryData<string> AddressUnderPayeeLayouts() =>
    [
        "check-cpa006-ca.cshtml", "check-voucher-top-us.cshtml",
        "check-voucher-middle-us.cshtml", "check-voucher-bottom-us.cshtml"
    ];

    public static TheoryData<string> StubLayouts() =>
    [
        "check-cpa006-ca", "check-cpa006-ca-window", "check-voucher-top-us",
        "check-voucher-middle-us", "check-voucher-bottom-us"
    ];

    // ── 1. 收款人地址 ───────────────────────────────────────────

    [Theory]
    [MemberData(nameof(AddressUnderPayeeLayouts))]
    public void PayeeAddress_HasADeclaredHeightThatEndsAboveTheWrittenAmount(string resourceFile)
    {
        var css = CheckTemplateHarness.ReadEmbeddedTemplate(resourceFile);
        var address = Rule(css, resourceFile, "payee-address");
        var legal = Rule(css, resourceFile, "legal");

        Regex.IsMatch(address, @"(?:^|;)\s*overflow\s*:\s*hidden").ShouldBeTrue(
            $"{resourceFile}: .payee-address must clip at its declared height, or a long address is drawn over the amount in words.");

        var bottom = Mm(address, "top", resourceFile) + Mm(address, "height", resourceFile);
        (Mm(legal, "top", resourceFile) - bottom).ShouldBeGreaterThanOrEqualTo(MinGapAboveLegalMm,
            $"{resourceFile}: the payee address block ends at {bottom}mm, too close to the written-amount line.");
    }

    [Theory]
    [MemberData(nameof(AddressUnderPayeeLayouts))]
    public void PayeeAddress_BoxHoldsTwoRows(string resourceFile)
    {
        var address = Rule(CheckTemplateHarness.ReadEmbeddedTemplate(resourceFile), resourceFile, "payee-address");

        // 行高必须是毫米数：倍数行高要乘上字号才知道一行多高，而「装得下两行」正是要算的东西。
        var rows = Mm(address, "height", resourceFile) / Mm(address, "line-height", resourceFile);
        rows.ShouldBeGreaterThanOrEqualTo(2m,
            $"{resourceFile}: the address box holds {rows:0.##} rows; a typical two- or three-line address needs two.");
    }

    [Theory]
    [MemberData(nameof(AddressUnderPayeeLayouts))]
    public async Task PayeeAddress_LinesFlowAsOneRun(string resourceFile)
    {
        var html = await RenderAsync(resourceFile,
            addressLines: ["Attn: Accounts Payable", "Unit 204, 77 City Centre Drive", "Mississauga, Ontario L5B 1M5"]);

        var block = Regex.Match(Body(html), @"<div class=""abs payee-address"">(.*?)</div>", RegexOptions.Singleline);
        block.Success.ShouldBeTrue($"{resourceFile}: no payee address block rendered.");
        // 每行是一个行内片段：叠成三个块就是三行高，正是压到大写金额上的那个形状
        Regex.Matches(block.Groups[1].Value, @"<span class=""payee-address-line"">").Count.ShouldBe(3);
        block.Groups[1].Value.ShouldNotContain("<div");
        block.Groups[1].Value.ShouldContain("<span class=\"payee-address-line\">Mississauga, Ontario L5B 1M5</span>");
    }

    [Theory]
    [MemberData(nameof(AddressUnderPayeeLayouts))]
    public async Task PayeeAddress_NoAddress_RendersNoBlock(string resourceFile)
    {
        var html = await RenderAsync(resourceFile, addressLines: []);
        Body(html).ShouldNotContain("payee-address");
    }

    /// <summary>开窗信封版：地址在固定高度的窗口块里，三行地址加收款人名要装得下。</summary>
    [Fact]
    public void WindowLayout_ThreeAddressLinesFitTheWindowBlock()
    {
        const string file = "check-cpa006-ca-window.cshtml";
        var css = CheckTemplateHarness.ReadEmbeddedTemplate(file);
        var window = Rule(css, file, "payee-window");
        var name = Rule(css, file, "payee-name");
        var address = Rule(css, file, "payee-address");

        // 收款人名按「normal」行高约 1.15 倍、留到 1.2 倍估；地址行高是声明的倍数
        var nameHeight = Pt(name, "font-size", file) * 1.2m * MmPerPt;
        var lineHeight = Pt(address, "font-size", file) * Number(address, "line-height", file) * MmPerPt;
        var needed = nameHeight + Mm(address, "padding-top", file) + 3 * lineHeight;

        needed.ShouldBeLessThanOrEqualTo(Mm(window, "height", file),
            $"{file}: payee name + three address lines need {needed:0.0}mm, the window block is {Mm(window, "height", file)}mm.");
    }

    // ── 2. 存根日期 ─────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(StubLayouts))]
    public async Task StubDate_IsHumanReadable(string templateName)
    {
        var html = await RenderAsync(templateName + ".cshtml", addressLines: []);

        CountOf(html, "<tr><th>Date</th><td>Dec 1, 2026</td></tr>").ShouldBe(2);   // 两联
        html.ShouldNotContain("<td>2026-12-01</td>");
    }

    [Theory]
    [InlineData("check-cpa006-ca.cshtml")]
    [InlineData("check-cpa006-ca-window.cshtml")]
    public async Task CanadianFace_KeepsTheCpaNumericDate(string resourceFile)
    {
        var html = await RenderAsync(resourceFile, addressLines: []);
        html.ShouldContain("<span class=\"date-value\">2026 12 01</span>");
    }

    [Fact]
    public void FormatStubDate_UsesAbbreviatedMonthRegardlessOfCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-CA");
            CheckDocumentModelFactory.FormatStubDate(new DateTime(2026, 12, 1)).ShouldBe("Dec 1, 2026");
            CheckDocumentModelFactory.FormatStubDate(new DateTime(2026, 11, 24)).ShouldBe("Nov 24, 2026");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // ── 3. 存根金额对齐 ─────────────────────────────────────────

    [Theory]
    [InlineData("2,788.46")]
    [InlineData("-161.91")]
    [InlineData("-2,648.55")]
    [InlineData("0.00")]
    [InlineData("$1,200.00")]
    [InlineData("-$1,200.00")]
    [InlineData("(161.91)")]
    [InlineData("−161.91")]
    [InlineData(" 1234.5 ")]
    public void IsAmountText_RecognisesAmounts(string value)
        => CheckDocumentModelFactory.IsAmountText(value).ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Jordan Example")]
    [InlineData("Nov 24, 2026 to Nov 30, 2026")]
    [InlineData("2026-0042")]
    [InlineData("2026")]
    [InlineData("40")]
    [InlineData("1,2345.00")]
    [InlineData("(161.91")]
    [InlineData("1.00 CAD")]
    public void IsAmountText_LeavesTextAndWholeNumbersAlone(string? value)
        => CheckDocumentModelFactory.IsAmountText(value).ShouldBeFalse();

    [Theory]
    [MemberData(nameof(StubLayouts))]
    public async Task StubAmounts_GoInTheRightAlignedCell_TextStaysLeft(string templateName)
    {
        var html = await RenderAsync(templateName + ".cshtml", addressLines: [], stubLines:
        [
            new CheckStubLine("Pay period", "Nov 24, 2026 to Nov 30, 2026"),
            new CheckStubLine("Gross pay", "2,788.46"),
            new CheckStubLine("Income tax", "-161.91"),
            new CheckStubLine("Deductions", null)
        ]);

        CountOf(html, "<th>Gross pay</th><td class=\"stub-num\"><span>2,788.46</span></td>").ShouldBe(2);
        CountOf(html, "<th>Income tax</th><td class=\"stub-num\"><span>-161.91</span></td>").ShouldBe(2);
        CountOf(html, "<th>Pay period</th><td>Nov 24, 2026 to Nov 30, 2026</td>").ShouldBe(2);
        CountOf(html, "<th>Deductions</th><td></td>").ShouldBe(2);

        // 规则真的在样式表里：右对齐 + 等宽数字
        var numRule = Regex.Match(html, @"^\.stub-num span\s*\{([^}]*)\}", RegexOptions.Multiline);
        numRule.Success.ShouldBeTrue($"{templateName}: no '.stub-num span' rule.");
        numRule.Groups[1].Value.ShouldContain("text-align: right");
        numRule.Groups[1].Value.ShouldContain("font-variant-numeric: tabular-nums");
    }

    // ── helpers ─────────────────────────────────────────────────

    private static Task<string> RenderAsync(
        string resourceFile, string[] addressLines, IReadOnlyList<CheckStubLine>? stubLines = null)
        => CheckTemplateHarness.RenderAsync(resourceFile, new CheckRenderRequest
        {
            Layout = CheckLayout.Voucher,
            StockType = CheckStockType.PrePrinted,
            Scheme = BankNumberScheme.CaEft,
            BankName = "Royal Bank of Canada",
            Issuer = new CheckIssuerInfo { Name = "Acme Legal Services" },
            Checks =
            [
                new CheckRenderItem
                {
                    CheckNumber = 1001,
                    PayeeName = "Jordan Example",
                    PayeeAddressLines = [.. addressLines],
                    Amount = 2648.55m,
                    Currency = "CAD",
                    AmountInWords = "Two Thousand Six Hundred Forty-Eight and 55/100 Dollars",
                    IssueDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
                    StubLines = stubLines == null ? [] : [.. stubLines]
                }
            ]
        });

    /// <summary>渲染出的标记（从 &lt;body&gt; 起），免得样式表注释里的类名被当成元素。</summary>
    private static string Body(string html) => html[html.IndexOf("<body>", StringComparison.Ordinal)..];

    private static int CountOf(string haystack, string needle) => haystack.Split(needle).Length - 1;

    private static string Rule(string css, string file, string className)
    {
        var m = Regex.Match(css, $@"^\.{Regex.Escape(className)}\s*\{{([^}}]*)\}}", RegexOptions.Multiline);
        m.Success.ShouldBeTrue($"{file}: no '.{className}' rule.");
        return m.Groups[1].Value;
    }

    private static decimal Mm(string rule, string property, string file) => Value(rule, property, "mm", file);

    private static decimal Pt(string rule, string property, string file) => Value(rule, property, "pt", file);

    private static decimal Number(string rule, string property, string file) => Value(rule, property, "", file);

    private static decimal Value(string rule, string property, string unit, string file)
    {
        var m = Regex.Match(rule, $@"(?:^|;)\s*{Regex.Escape(property)}\s*:\s*(-?[\d.]+){unit}\s*(?:;|$)");
        m.Success.ShouldBeTrue($"{file}: '{property}' is not declared in {(unit.Length == 0 ? "a unitless number" : unit)}.");
        return decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
    }
}
