using System.Security;

namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 递归扫描字体目录，把找到的每个 .ttf / .ttc / .otf 文件描述成字面（不载入轮廓）。
/// </summary>
/// <remarks>
/// <para>
/// 字体目录里可以有任何东西：坏文件、不支持的格式、读不了的文件、指回上级目录的符号链接。
/// 这些一律安静地跳过，扫描既不抛异常也不中途停下；跳过的只是那一个文件或目录。
/// 描述单个文件时连意料之外的异常也吞掉（见 <see cref="Scan"/> 里的说明）。
/// </para>
/// <para>
/// 遍历有界：深度不超过 <see cref="MaxDepth"/>，目录数不超过 <see cref="MaxDirectories"/>，文件数不超过
/// <see cref="MaxFiles"/>；符号链接指向的目录按最终目标去重，链接成环的目录树不会让扫描转圈。
/// 同一个文件经不同链接出现多次时也只描述一次。
/// </para>
/// </remarks>
internal static class FontDirectoryScanner
{
    /// <summary>目录嵌套深度上限（真实字体目录不超过四五层）。</summary>
    public const int MaxDepth = 16;

    /// <summary>扫描的目录数上限。</summary>
    public const int MaxDirectories = 10_000;

    /// <summary>描述的字体文件数上限（装了大量字体的 Windows 机器也只有几千个）。</summary>
    public const int MaxFiles = 50_000;

    private static readonly string[] FontExtensions = [".ttf", ".ttc", ".otf"];

    /// <summary>
    /// 扫描这些目录（不存在的跳过），返回全部能用的字面，按文件路径排序（结果不随目录枚举顺序变化）。
    /// </summary>
    public static IReadOnlyList<FontFaceEntry> Scan(IEnumerable<string> directories)
    {
        Check.NotNull(directories);

        var files = FindFontFiles(directories);
        files.Sort(StringComparer.Ordinal);

        var entries = new List<FontFaceEntry>();
        foreach (var file in files)
        {
            var source = FontSource.FromFile(file);
            IReadOnlyList<FontFaceDescription> faces;
            try
            {
                faces = FontFileScanner.Describe(source);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // 这里刻意比别处宽：解析器对坏字体只该抛 FontFormatException（模糊测试经 FontCollection 守着这一点），
                // 但万一某个文件触发了解析器缺陷，后果也只能是跳过这个文件，不能让整个系统字体表
                // （它的结果被 Lazy 缓存）从此不可用。
                continue;
            }

            foreach (var face in faces)
            {
                entries.Add(new FontFaceEntry(face, source));
            }
        }

        return entries;
    }

    private static List<string> FindFontFiles(IEnumerable<string> roots)
    {
        var files = new List<string>();
        var seenFiles = new HashSet<string>(StringComparer.Ordinal);
        var seenDirectories = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<(string Path, int Depth)>();
        foreach (var root in roots)
        {
            if (!string.IsNullOrWhiteSpace(root))
            {
                pending.Push((root, 0));
            }
        }

        var directoryCount = 0;
        while (pending.Count > 0 && directoryCount < MaxDirectories && files.Count < MaxFiles)
        {
            var (directory, depth) = pending.Pop();
            var canonical = Canonicalize(directory, isDirectory: true);
            if (canonical is null || !seenDirectories.Add(canonical))
            {
                continue;
            }

            directoryCount++;
            foreach (var file in EnumerateSafely(directory, files: true))
            {
                if (files.Count >= MaxFiles)
                {
                    break;
                }

                if (HasFontExtension(file) && Canonicalize(file, isDirectory: false) is { } target && seenFiles.Add(target))
                {
                    files.Add(file);
                }
            }

            if (depth < MaxDepth)
            {
                foreach (var subdirectory in EnumerateSafely(directory, files: false))
                {
                    pending.Push((subdirectory, depth + 1));
                }
            }
        }

        return files;
    }

    /// <summary>
    /// 列出一个目录里的文件或子目录（不递归）；目录不存在、没有权限、枚举中途出错都返回已经拿到的部分。
    /// </summary>
    private static List<string> EnumerateSafely(string directory, bool files)
    {
        var result = new List<string>();
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = 0 };
            var entries = files ? Directory.EnumerateFiles(directory, "*", options) : Directory.EnumerateDirectories(directory, "*", options);
            foreach (var entry in entries)
            {
                result.Add(entry);
            }
        }
        catch (Exception ex) when (IsSkippable(ex))
        {
            // 只丢掉这一个目录（或它剩下的部分）。
        }

        return result;
    }

    /// <summary>
    /// 路径的规范形式：绝对路径，符号链接解析到最终目标。解析失败（悬空链接等）返回 null，调用方跳过它。
    /// </summary>
    private static string? Canonicalize(string path, bool isDirectory)
    {
        try
        {
            FileSystemInfo info = isDirectory ? new DirectoryInfo(path) : new FileInfo(path);
            if (info.LinkTarget is not null)
            {
                var target = info.ResolveLinkTarget(returnFinalTarget: true);
                if (target is null || !target.Exists)
                {
                    return null;
                }

                info = target;
            }
            else if (!info.Exists)
            {
                return null;
            }

            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(info.FullName));
        }
        catch (Exception ex) when (IsSkippable(ex))
        {
            return null;
        }
    }

    private static bool HasFontExtension(string path)
    {
        var extension = Path.GetExtension(path);
        foreach (var candidate in FontExtensions)
        {
            if (string.Equals(extension, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 扫描时可以跳过的失败：字体本身不能用，或文件系统不让读。别的异常（解析器缺陷）照常抛出，不被掩盖。
    /// </summary>
    private static bool IsSkippable(Exception ex) =>
        ex is FontFormatException or IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;
}
