using Tnzi.Imaging.Raster.Text;

namespace Tnzi.Imaging.Raster;

/// <summary>
/// 本机安装的字体：第一次使用时扫描一次平台的字体目录，之后一直用那次的结果。
/// </summary>
/// <remarks>
/// <para>
/// 扫描的目录：Windows 是 <c>%WINDIR%\Fonts</c> 与当前用户的字体目录（<c>%LOCALAPPDATA%\Microsoft\Windows\Fonts</c>）；
/// macOS 是 <c>/System/Library/Fonts</c>、<c>/Library/Fonts</c>、<c>~/Library/Fonts</c>；
/// 其余（Linux 等）是 <c>/usr/share/fonts</c>、<c>/usr/local/share/fonts</c>、<c>~/.fonts</c>、<c>~/.local/share/fonts</c>。
/// 都递归扫描，只看 .ttf、.ttc、.otf 文件。
/// </para>
/// <para>
/// 扫描很便宜：每个文件只读表目录与 name、OS/2、head 三张小表。字面的完整数据在第一次用到它时才读入，
/// 读一次、缓存下来。坏文件与不支持的文件（CFF 轮廓的 .otf、只有位图的字体）安静地跳过，扫描从不抛异常。
/// 扫描之后才装上的字体看不到，需要的话用 <see cref="FontCollection"/> 自己加。
/// </para>
/// <para>线程安全：并发的第一次访问只扫描一次。</para>
/// </remarks>
[ExperimentalApi(Reason = "Text rendering is a minimal TrueType reader and layout; its options may still change")]
public static class SystemFonts
{
    private static readonly Lazy<FontCollection> Collection = new(Scan, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>本机全部可用的字体家族。</summary>
    public static IReadOnlyList<FontFamily> Families => Collection.Value.Families;

    /// <summary>
    /// 按家族名查找本机字体（不区分大小写）。
    /// </summary>
    /// <param name="familyName">家族名，例如 "DejaVu Sans"。</param>
    /// <param name="family">找到的家族。</param>
    public static bool TryGet(string familyName, out FontFamily family) => Collection.Value.TryGet(familyName, out family);

    /// <summary>
    /// 当前平台的字体目录。
    /// </summary>
    internal static IReadOnlyList<string> GetFontDirectories()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var directories = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            directories.Add(Environment.GetFolderPath(Environment.SpecialFolder.Fonts));
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (localAppData.Length > 0)
            {
                directories.Add(Path.Combine(localAppData, "Microsoft", "Windows", "Fonts"));
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            directories.Add("/System/Library/Fonts");
            directories.Add("/Library/Fonts");
            AddUnderHome(directories, home, "Library", "Fonts");
        }
        else
        {
            directories.Add("/usr/share/fonts");
            directories.Add("/usr/local/share/fonts");
            AddUnderHome(directories, home, ".fonts");
            AddUnderHome(directories, home, ".local", "share", "fonts");
        }

        return [.. directories.Where(d => d.Length > 0)];
    }

    private static void AddUnderHome(List<string> directories, string home, params string[] parts)
    {
        if (home.Length > 0)
        {
            directories.Add(Path.Combine([home, .. parts]));
        }
    }

    private static FontCollection Scan()
    {
        var collection = new FontCollection();
        collection.AddEntries(FontDirectoryScanner.Scan(GetFontDirectories()));
        return collection;
    }
}
