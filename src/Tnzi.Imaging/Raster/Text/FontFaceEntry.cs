namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 家族里的一个字面：扫描得到的描述，加上按需载入、载入一次就缓存的完整字面。
/// </summary>
/// <remarks>
/// 线程安全：并发的第一次使用只载入一次（<see cref="LazyThreadSafetyMode.ExecutionAndPublication"/>）。
/// 载入失败同样被缓存：一个坏文件不会在每次请求时被重新读一遍、重新失败一遍。
/// </remarks>
internal sealed class FontFaceEntry
{
    private readonly Lazy<FontFace> _face;

    /// <summary>
    /// 新建一个字面条目。
    /// </summary>
    /// <param name="description">扫描得到的描述。</param>
    /// <param name="source">字体文件来源（同一文件的各字面共用）。</param>
    public FontFaceEntry(FontFaceDescription description, FontSource source)
    {
        Description = Check.NotNull(description);
        Source = Check.NotNull(source);
        _face = new Lazy<FontFace>(() => FontFace.Load(Source.GetAllBytes(), Description.FaceOffset), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>扫描得到的描述。</summary>
    public FontFaceDescription Description { get; }

    /// <summary>字体文件来源。</summary>
    public FontSource Source { get; }

    /// <summary>
    /// 完整载入的字面（第一次访问时载入）。
    /// </summary>
    /// <exception cref="FontFormatException">文件读不了、不是 TrueType 轮廓字体或结构损坏。</exception>
    public FontFace Load() => _face.Value;
}
