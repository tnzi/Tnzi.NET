using System.ComponentModel;
using System.Diagnostics;
using Tnzi.Imaging.Raster.Text;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 字体目录扫描：坏文件、不支持的格式、成环的符号链接都安静地跳过；字面在第一次使用时才载入。
/// </summary>
public sealed class FontDirectoryScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"tnzi-fonts-{Guid.NewGuid():N}");

    public FontDirectoryScannerTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响测试结论
        }
    }

    private string Write(string relativePath, byte[] data)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static byte[] Bold() => TestFonts.Populate(new TestFontBuilder { SubfamilyName = "Bold", WeightClass = 700, FsSelection = 0x20, MacStyle = 1, UnitsPerEm = 2000 }).Build();

    private static FontCollection Collect(IReadOnlyList<FontFaceEntry> entries)
    {
        var collection = new FontCollection();
        collection.AddEntries(entries);
        return collection;
    }

    [Fact]
    public void Broken_and_unsupported_files_are_skipped_silently()
    {
        Write("good.ttf", TestFonts.StandardBytes());
        Write(Path.Combine("nested", "deeper", "BOLD.TTF"), Bold());
        Write("collection.ttc", TestFontBuilder.Collection(TestFonts.Populate(new TestFontBuilder { FamilyName = "Alpha Sans" }).Build(), TestFonts.Populate(new TestFontBuilder { FamilyName = "Beta Sans" }).Build()));
        Write("junk.ttf", [.. Enumerable.Range(0, 3000).Select(i => (byte)(i * 37))]);
        Write("empty.otf", []);
        Write("million-faces.ttc", [0x74, 0x74, 0x63, 0x66, 0, 1, 0, 0, 0, 0x0F, 0x42, 0x40, 0, 0, 0, 0]);
        Write("truncated.ttf", TestFonts.StandardBytes()[..200]);
        var cff = TestFonts.Populate(new TestFontBuilder { SfntVersion = 0x4F54544F });
        cff.OmittedTables.Add("glyf");
        cff.TableOverrides["CFF "] = new byte[32];
        Write("cff.otf", cff.Build());
        Write("readme.txt", TestFonts.StandardBytes());

        var entries = FontDirectoryScanner.Scan([_root, Path.Combine(_root, "does-not-exist"), string.Empty]);

        var collection = Collect(entries);
        collection.Families.Select(f => f.Name).Order().ShouldBe(["Alpha Sans", "Beta Sans", "Test Sans"]);
        collection.TryGet("Test Sans", out var family).ShouldBeTrue();
        family.CreateFont(1000f, FontStyle.Bold).MeasureText("S").Width.ShouldBe(350f);
        family.CreateFont(1000f).MeasureText("S").Width.ShouldBe(700f);
    }

    [Fact]
    public void Symbolic_link_cycles_and_duplicate_links_do_not_repeat_the_scan()
    {
        Write(Path.Combine("a", "good.ttf"), TestFonts.StandardBytes());
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_root, "a", "loop"), _root);
            File.CreateSymbolicLink(Path.Combine(_root, "alias.ttf"), Path.Combine(_root, "a", "good.ttf"));
            File.CreateSymbolicLink(Path.Combine(_root, "dangling.ttf"), Path.Combine(_root, "missing.ttf"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // 这台机器不让建符号链接（Windows 没有开发者模式）：没有可测的
            return;
        }

        var entries = FontDirectoryScanner.Scan([_root]);

        entries.Count.ShouldBe(1);
        Collect(entries).Families.Single().Faces.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Named_pipes_with_a_font_extension_do_not_block_the_scan()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return;
        }

        Write("good.ttf", TestFonts.StandardBytes());
        var pipe = Path.Combine(_root, "pipe.ttf");
        var hiddenPipe = Path.Combine(_root, "realfifo");
        try
        {
            using var mkfifo = Process.Start(new ProcessStartInfo("mkfifo", [pipe, hiddenPipe]) { UseShellExecute = false });
            mkfifo!.WaitForExit();
        }
        catch (Win32Exception)
        {
            // 没有 mkfifo：没有可测的
            return;
        }

        if (!File.Exists(pipe) || !File.Exists(hiddenPipe))
        {
            return;
        }

        // 指向管道的链接（链接自己的「大小」是链接文本的长度，远大于 12）与两级链接
        var link = Path.Combine(_root, "link-to-fifo.ttf");
        var chain = Path.Combine(_root, "chain.ttf");
        File.CreateSymbolicLink(link, hiddenPipe);
        File.CreateSymbolicLink(chain, link);

        // 打开一个没有写端的命名管道会永远阻塞：扫描与 Add 都必须在打开之前就把它拒绝。
        // 放进 Task 并限时，回归时测试失败而不是挂住整个测试进程。
        var entries = await Task.Run(() => FontDirectoryScanner.Scan([_root])).WaitAsync(TimeSpan.FromSeconds(10));
        entries.Count.ShouldBe(1);
        foreach (var path in new[] { pipe, link, chain })
        {
            var add = Task.Run(() => Should.Throw<FontFormatException>(() => new FontCollection().Add(path)));
            (await add.WaitAsync(TimeSpan.FromSeconds(10))).Message.ShouldContain("too short");
        }
    }

    [Fact]
    public void Adding_a_directory_or_a_dangling_link_fails_cleanly()
    {
        var directory = Path.Combine(_root, "folder.ttf");
        Directory.CreateDirectory(directory);
        Should.Throw<FontFormatException>(() => new FontCollection().Add(directory)).Message.ShouldContain("directory");

        var dangling = Path.Combine(_root, "dangling.ttf");
        try
        {
            File.CreateSymbolicLink(dangling, Path.Combine(_root, "missing.ttf"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return;
        }

        Should.Throw<FileNotFoundException>(() => new FontCollection().Add(dangling));
    }

    [Fact]
    public void Scanning_reads_no_outlines_and_a_face_deleted_afterwards_fails_only_on_use()
    {
        var path = Write("good.ttf", TestFonts.StandardBytes());
        var family = Collect(FontDirectoryScanner.Scan([_root])).Families.Single();

        File.Delete(path);

        Should.Throw<FontFormatException>(() => family.CreateFont(12f)).InnerException.ShouldBeOfType<FontFormatException>();
    }

    [Fact]
    public void A_corrupt_face_falls_back_to_another_face_of_the_family()
    {
        // 粗体文件只在 glyf 之外损坏（loca 指出 glyf）：扫描读的那几张表完好，载入时才发现。
        var bold = Bold();
        var (locaOffset, locaLength) = TestFontBuilder.FindTable(bold, "loca");
        bold[locaOffset + locaLength - 2] = 0xFF;
        bold[locaOffset + locaLength - 3] = 0xFF;
        Write("bold.ttf", bold);
        Write("regular.ttf", TestFonts.StandardBytes());

        var family = Collect(FontDirectoryScanner.Scan([_root])).Families.Single();

        family.Faces.Count.ShouldBe(2);
        family.CreateFont(1000f, FontStyle.Bold).Style.ShouldBe(FontStyle.Regular);
    }

    [Fact]
    public void Font_directories_follow_the_platform()
    {
        var directories = SystemFonts.GetFontDirectories();

        directories.ShouldNotBeEmpty();
        if (OperatingSystem.IsLinux())
        {
            directories.ShouldContain("/usr/share/fonts");
            directories.ShouldContain("/usr/local/share/fonts");
            directories.ShouldContain(d => d.EndsWith(Path.Combine(".local", "share", "fonts"), StringComparison.Ordinal));
        }
    }
}
