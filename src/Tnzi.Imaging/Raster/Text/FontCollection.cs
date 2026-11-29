using Tnzi.Imaging.Raster.Text;

namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一组字体家族：从文件或字节加入 TrueType 字体（.ttf，或含多个字面的 .ttc），按家族名查找。
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Add(string)"/> 与 <see cref="Add(byte[])"/> 当场载入并验证每个字面：一个加不进来的文件在加入时就报错，
/// 而不是等到第一次画字。一个文件要么全部字面都加入，要么一个都不加入。
/// 只收 TrueType（glyf）轮廓的字体；CFF 轮廓（'OTTO'）的字体被拒绝。
/// </para>
/// <para>线程安全：加入与查找可以并发。</para>
/// </remarks>
[ExperimentalApi(Reason = "Text rendering is a minimal TrueType reader and layout; its options may still change")]
public sealed class FontCollection
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, FontFamily> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<FontFamily> _families = [];

    /// <summary>全部家族（加入顺序；同一家族后来加入的字面并进原来的位置）。返回的是快照。</summary>
    public IReadOnlyList<FontFamily> Families
    {
        get
        {
            lock (_gate)
            {
                return _families;
            }
        }
    }

    /// <summary>
    /// 加入一个字体文件。
    /// </summary>
    /// <param name="path">.ttf 或 .ttc 文件路径。</param>
    /// <returns>这次加入（或并入了新字面）的家族。</returns>
    /// <exception cref="FontFormatException">不是 TrueType 轮廓字体、文件损坏，或路径（解析符号链接之后）不是普通文件。</exception>
    /// <exception cref="IOException">文件读不了（不存在、被占用、符号链接成环……）。</exception>
    /// <exception cref="UnauthorizedAccessException">没有读权限。</exception>
    public IReadOnlyList<FontFamily> Add(string path)
    {
        Check.NotNullOrWhiteSpace(path);
        return AddLoaded(FontSource.FromFile(path));
    }

    /// <summary>
    /// 加入一份字体文件的字节（会复制一份，之后改调用方的数组不影响这里）。
    /// </summary>
    /// <param name="data">.ttf 或 .ttc 文件的全部字节。</param>
    /// <returns>这次加入（或并入了新字面）的家族。</returns>
    /// <exception cref="FontFormatException">不是 TrueType 轮廓字体，或数据损坏。</exception>
    public IReadOnlyList<FontFamily> Add(byte[] data)
    {
        Check.NotNull(data);
        return AddLoaded(FontSource.FromBytes([.. data]));
    }

    /// <summary>
    /// 按家族名查找（不区分大小写）。也接受与排版家族名不同的老式家族名（name ID 1），
    /// 例如 "Noto Sans SemiBold" 找到的是 "Noto Sans"。
    /// </summary>
    /// <param name="familyName">家族名。</param>
    /// <param name="family">找到的家族。</param>
    public bool TryGet(string familyName, out FontFamily family)
    {
        Check.NotNull(familyName);
        lock (_gate)
        {
            if (_byName.TryGetValue(familyName, out family!))
            {
                return true;
            }

            return _aliases.TryGetValue(familyName, out var primary) && _byName.TryGetValue(primary, out family!);
        }
    }

    /// <summary>
    /// 加入已经描述好的字面，不载入它们（系统字体扫描用：字面第一次使用时才载入）。
    /// </summary>
    /// <returns>这次加入（或并入了新字面）的家族。</returns>
    internal IReadOnlyList<FontFamily> AddEntries(IReadOnlyList<FontFaceEntry> entries)
    {
        Check.NotNull(entries);
        lock (_gate)
        {
            var families = new List<FontFamily>(_families);
            var touched = new List<string>();
            foreach (var group in entries.GroupBy(e => e.Description.FamilyName, StringComparer.OrdinalIgnoreCase))
            {
                FontFamily family;
                if (_byName.TryGetValue(group.Key, out var existing))
                {
                    family = new FontFamily(existing.Name, [.. existing.Faces, .. group]);
                    families[families.IndexOf(existing)] = family;
                }
                else
                {
                    family = new FontFamily(group.Key, [.. group]);
                    families.Add(family);
                }

                _byName[family.Name] = family;
                _aliases.Remove(family.Name);
                touched.Add(family.Name);
                AddAliases(group, family.Name);
            }

            _families = families.AsReadOnly();
            return [.. touched.Distinct(StringComparer.OrdinalIgnoreCase).Select(name => _byName[name])];
        }
    }

    private void AddAliases(IEnumerable<FontFaceEntry> faces, string familyName)
    {
        foreach (var face in faces)
        {
            var legacy = face.Description.LegacyFamilyName;
            if (!string.Equals(legacy, familyName, StringComparison.OrdinalIgnoreCase) && !_byName.ContainsKey(legacy))
            {
                _aliases.TryAdd(legacy, familyName);
            }
        }
    }

    private IReadOnlyList<FontFamily> AddLoaded(FontSource source)
    {
        var descriptions = FontFileScanner.Describe(source);
        var entries = new FontFaceEntry[descriptions.Count];
        for (var i = 0; i < entries.Length; i++)
        {
            entries[i] = new FontFaceEntry(descriptions[i], source);

            // 当场载入：结构问题在加入时暴露，而且全部字面都通过之后才动集合。
            entries[i].Load();
        }

        return AddEntries(entries);
    }
}
