using Xunit.Abstractions;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 字体解析器的模糊测试：合成字体（覆盖全部字形种类、短 loca、集合）与一个真实字体的子集，合计 6,000 次随机变异，
/// 外加逐位置截断。只允许 <see cref="FontFormatException"/>。
/// </summary>
public class FontFuzzTests(ITestOutputHelper output)
{
    /// <summary>覆盖标准字体每一种字形（简单、带洞、各种组合、曲线外起笔）、缺字与代理对。</summary>
    private const string SyntheticText = "SOCQTPKXR Z\U0001F600中";

    /// <summary>子集里的全部字符（含两个组合字形 é、ñ）与一个缺字。</summary>
    private const string SubsetText = "AaBbgQ08%&@éÅñ?Z";

    [Fact]
    public void Synthetic_font_survives_mutation()
    {
        Report("synthetic", FontFuzz.Run(TestFonts.StandardBytes(), SyntheticText, 2000, 1));
    }

    [Fact]
    public void Synthetic_font_with_short_loca_survives_mutation()
    {
        Report("short loca", FontFuzz.Run(TestFonts.Populate(new TestFontBuilder { LongLoca = false }).Build(), SyntheticText, 1000, 2));
    }

    [Fact]
    public void Synthetic_collection_survives_mutation()
    {
        var bold = TestFonts.Populate(new TestFontBuilder { SubfamilyName = "Bold", WeightClass = 700, FsSelection = 0x20, MacStyle = 1 }).Build();
        Report("collection", FontFuzz.Run(TestFontBuilder.Collection(TestFonts.StandardBytes(), bold), SyntheticText, 1000, 3));
    }

    [Fact]
    public void Real_font_subset_survives_mutation()
    {
        var sample = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Raster", "Text", "Assets", "dejavu-sans-bold-subset.ttf"));
        Report("DejaVu subset", FontFuzz.Run(sample, SubsetText, 2000, 4));
    }

    private void Report(string name, int survived)
    {
        output.WriteLine($"{name}: {survived} mutations loaded and drew completely");

        // 变异若全部在表目录就被拒掉，模糊测试等于没有测到表解析与轮廓解析。
        survived.ShouldBeGreaterThan(100);
    }
}
