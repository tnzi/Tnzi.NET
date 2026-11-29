using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Tnzi.Imaging.Raster.Text;
using Xunit.Abstractions;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 与独立实现（fontTools）读出的结果对照：字形编号、前进宽度、轮廓点（组合字形已展开）、度量、家族名与粗体判定。
/// </summary>
/// <remarks>
/// <para>
/// 参考数据由 <c>Assets/generate.py</c> 生成。提交进仓库的 DejaVu Sans Bold 子集总是对照；
/// 本机装着的字体（DejaVu、Liberation、IPAGothic、文泉驿正黑）只在找到、且 SHA-256 与生成参考数据时那个文件一致时才对照：
/// 别的机器（CI）上没装或版本不同，就只断言能断言的部分。
/// </para>
/// </remarks>
public class FontReferenceTests(ITestOutputHelper output)
{
    private static readonly string AssetDirectory = Path.Combine(AppContext.BaseDirectory, "Raster", "Text", "Assets");

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Lazy<Dictionary<string, string>> InstalledFiles = new(FindInstalledFontFiles);

    [Fact]
    public void Committed_subset_matches_fontTools_exactly()
    {
        var reference = LoadReference().Subset;
        var path = Path.Combine(AssetDirectory, reference.File);
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))).ShouldBe(reference.Sha256);

        var compared = Compare(reference, path);

        compared.ShouldBeGreaterThan(10);
    }

    [Fact]
    public void Installed_fonts_match_fontTools_when_they_are_the_reference_files()
    {
        var compared = 0;
        foreach (var reference in LoadReference().Installed)
        {
            if (!InstalledFiles.Value.TryGetValue(reference.File, out var path))
            {
                output.WriteLine($"{reference.File}: not installed, skipped");
                continue;
            }

            if (Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) != reference.Sha256)
            {
                output.WriteLine($"{reference.File}: a different version is installed, skipped");
                continue;
            }

            var samples = Compare(reference, path);
            output.WriteLine($"{reference.File} face {reference.FaceIndex}: {samples} glyphs identical to fontTools");
            compared++;
        }

        output.WriteLine($"{compared} installed faces compared");
    }

    [Fact]
    public void SystemFonts_finds_the_common_Linux_families_with_their_bold_faces()
    {
        SystemFonts.Families.ShouldNotBeNull();
        foreach (var name in new[] { "DejaVu Sans", "Liberation Sans" })
        {
            if (!SystemFonts.TryGet(name, out var family))
            {
                output.WriteLine($"{name}: not installed");
                continue;
            }

            family.Name.ShouldBe(name);
            var bold = family.CreateFont(20f, FontStyle.Bold);
            var regular = family.CreateFont(20f);
            output.WriteLine($"{name}: {family.Faces.Count} faces; bold {bold.Style}, regular {regular.Style}");

            bold.Style.ShouldBe(FontStyle.Bold);
            regular.Style.ShouldBe(FontStyle.Regular);
            bold.HasGlyph('A').ShouldBeTrue();
            bold.MeasureText("AB").Width.ShouldBeGreaterThan(regular.MeasureText("AB").Width);
            bold.CreateTextPath("Ab", new PointF(10, 10)).Figures.Count.ShouldBeGreaterThan(2);
        }

        SystemFonts.TryGet("dejavu sans", out _).ShouldBe(SystemFonts.TryGet("DejaVu Sans", out _));
        SystemFonts.TryGet("No Such Family 1234", out _).ShouldBeFalse();
    }

    [Fact]
    public void SystemFonts_cjk_families_cover_chinese_characters()
    {
        foreach (var name in new[] { "WenQuanYi Zen Hei", "IPAGothic" })
        {
            if (SystemFonts.TryGet(name, out var family))
            {
                var font = family.CreateFont(24f, FontStyle.Bold);
                font.HasGlyph('中').ShouldBeTrue();
                font.CreateTextPath("中", new PointF(12, 12), HorizontalAlignment.Center, VerticalAlignment.Center).Figures.ShouldNotBeEmpty();
            }
        }
    }

    [Fact]
    public void Measure_scan_and_path_building_time()
    {
        var directories = SystemFonts.GetFontDirectories();
        var watch = Stopwatch.StartNew();
        var entries = FontDirectoryScanner.Scan(directories);
        var scan = watch.Elapsed;
        var collection = new FontCollection();
        collection.AddEntries(entries);
        output.WriteLine($"scan of {string.Join(", ", directories)}: {entries.Count} faces in {collection.Families.Count} families, {scan.TotalMilliseconds:F0} ms");

        if (!collection.TryGet("DejaVu Sans", out var family))
        {
            return;
        }

        watch.Restart();
        var font = family.CreateFont(32f, FontStyle.Bold);
        var first = font.CreateTextPath("AbC8", new PointF(50, 20), HorizontalAlignment.Center, VerticalAlignment.Center);
        var firstUse = watch.Elapsed;

        const int Rounds = 2000;
        watch.Restart();
        for (var i = 0; i < Rounds; i++)
        {
            font.CreateTextPath("AbC8", new PointF(50, 20), HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        var perPath = watch.Elapsed / Rounds;
        output.WriteLine($"first use (load face + path): {firstUse.TotalMilliseconds:F2} ms; 4-character path: {perPath.TotalMicroseconds:F1} us ({first.Figures.Count} figures)");

        // 只防数量级的退化（相对实测值放宽到远超 10 倍）
        perPath.ShouldBeLessThan(TimeSpan.FromMilliseconds(50));
    }

    private static int Compare(FontReference reference, string path)
    {
        var data = File.ReadAllBytes(path);
        long[] offsets;
        using (var reader = new FontSourceReader(data))
        {
            offsets = SfntHeader.ReadFaceOffsets(reader);
        }

        var face = FontFace.Load(data, offsets[reference.FaceIndex]);
        face.UnitsPerEm.ShouldBe(reference.UnitsPerEm);
        face.Ascender.ShouldBe(reference.Ascender);
        face.Descender.ShouldBe(reference.Descender);

        var description = FontFileScanner.Describe(FontSource.FromBytes(data))[reference.FaceIndex];
        description.FamilyName.ShouldBe(reference.Family);
        description.IsBold.ShouldBe(reference.Bold);

        foreach (var sample in reference.Samples)
        {
            var label = $"{reference.File} U+{sample.CodePoint:X4}";
            var glyph = face.GetGlyphIndex(sample.CodePoint);
            glyph.ShouldBe(sample.Glyph, label);
            face.GetAdvanceWidth(glyph).ShouldBe(sample.Advance, label);

            var outline = face.GetOutline(glyph);
            outline.ContourEnds.ToArray().ShouldBe(sample.ContourEnds, label);
            var points = outline.Points.ToArray().SelectMany(p => new[] { p.X, p.Y, p.OnCurve ? 1f : 0f }).ToArray();
            points.Length.ShouldBe(sample.Points.Length, label);
            for (var i = 0; i < points.Length; i++)
            {
                points[i].ShouldBe(sample.Points[i], 0.001f, $"{label} value {i}");
            }
        }

        return reference.Samples.Length;
    }

    private static FontReferenceFile LoadReference() =>
        JsonSerializer.Deserialize<FontReferenceFile>(File.ReadAllText(Path.Combine(AssetDirectory, "font-reference.json")), JsonOptions)!;

    private static Dictionary<string, string> FindInstalledFontFiles()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 };
        foreach (var directory in SystemFonts.GetFontDirectories().Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.tt?", options))
            {
                found.TryAdd(Path.GetFileName(file), file);
            }
        }

        return found;
    }
}
