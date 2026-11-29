namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 一个字体文件的来源：磁盘上的路径，或调用方交来的一份字节（已复制，调用方之后改它的数组不影响这里）。
/// </summary>
/// <remarks>
/// <para>
/// 扫描只经 <see cref="OpenReader"/> 按偏移读几小段（表目录、name、OS/2、head），不读整个文件；
/// 真正用到某个字面时才经 <see cref="GetAllBytes"/> 读入整个文件，读一次、缓存下来，
/// 同一个 .ttc 里的各字面共用这一份（它们的 glyf 等表本来就是共享的）。
/// </para>
/// <para>线程安全：整份数据的读入由 <see cref="Lazy{T}"/> 保证只发生一次，失败也只失败一次（异常被缓存）。</para>
/// </remarks>
internal sealed class FontSource
{
    private readonly string? _path;
    private readonly byte[]? _bytes;
    private readonly Lazy<byte[]> _allBytes;

    private FontSource(string? path, byte[]? bytes)
    {
        _path = path;
        _bytes = bytes;
        _allBytes = new Lazy<byte[]>(ReadAllBytes, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>来源的描述（文件路径，或内存来源的占位名），用于异常信息。</summary>
    public string Description => _path ?? "<memory>";

    /// <summary>
    /// 磁盘文件来源。
    /// </summary>
    /// <param name="path">文件路径。</param>
    public static FontSource FromFile(string path) => new(Check.NotNullOrWhiteSpace(path), null);

    /// <summary>
    /// 内存来源。<paramref name="ownedBytes"/> 的所有权移交给本实例，调用方不得再改它。
    /// </summary>
    /// <param name="ownedBytes">字体文件的全部字节。</param>
    public static FontSource FromBytes(byte[] ownedBytes)
    {
        Check.NotNull(ownedBytes);
        if (ownedBytes.LongLength > FontLimits.MaxFileBytes)
        {
            throw new FontFormatException($"The font data is {ownedBytes.LongLength} bytes; at most {FontLimits.MaxFileBytes} bytes are accepted.");
        }

        return new FontSource(null, ownedBytes);
    }

    /// <summary>
    /// 打开一个按偏移读取的读取器（扫描用）。用完必须释放。
    /// </summary>
    public FontSourceReader OpenReader() => _bytes is not null ? new FontSourceReader(_bytes) : FontSourceReader.OpenFile(_path!);

    /// <summary>
    /// 整个文件的字节（第一次调用时读入并缓存）。
    /// </summary>
    /// <exception cref="FontFormatException">文件超过 <see cref="FontLimits.MaxFileBytes"/>、读不了或读的过程中变短了。</exception>
    public byte[] GetAllBytes() => _allBytes.Value;

    private byte[] ReadAllBytes()
    {
        if (_bytes is not null)
        {
            return _bytes;
        }

        try
        {
            using var reader = FontSourceReader.OpenFile(_path!);
            if (reader.Length > FontLimits.MaxFileBytes)
            {
                throw new FontFormatException($"Font file '{_path}' is {reader.Length} bytes; at most {FontLimits.MaxFileBytes} bytes are accepted.");
            }

            return reader.Read(0, (int)reader.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 扫描之后文件被删、被换、权限变了：对调用方而言就是「这个字体用不了」，与损坏同一种失败。
            throw new FontFormatException($"Font file '{_path}' could not be read: {ex.Message}", ex);
        }
    }
}
