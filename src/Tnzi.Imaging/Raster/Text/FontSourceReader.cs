using Microsoft.Win32.SafeHandles;

namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 按偏移读取字体来源的一小段字节：文件来源用一个打开的句柄做定位读取，内存来源直接复制。
/// </summary>
/// <remarks>
/// 扫描字体目录时每个文件只读表目录与几张小表，几百个文件的扫描因此只是几千次小读取，
/// 而不是把几百 MB 的字体全部读进内存。
/// </remarks>
internal sealed class FontSourceReader : IDisposable
{
    private readonly SafeFileHandle? _handle;
    private readonly byte[]? _bytes;

    /// <summary>
    /// 内存来源的读取器。
    /// </summary>
    public FontSourceReader(byte[] bytes)
    {
        _bytes = Check.NotNull(bytes);
        Length = bytes.LongLength;
    }

    private FontSourceReader(SafeFileHandle handle)
    {
        _handle = handle;
        Length = RandomAccess.GetLength(handle);
    }

    /// <summary>来源的总长度（字节）。</summary>
    public long Length { get; }

    /// <summary>
    /// 只读打开一个文件。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 字体目录里可能有命名管道、设备文件，或指向它们的符号链接（可以是一串链接）；打开一个没有写端的命名管道
    /// 会一直阻塞，而系统字体扫描在 <see cref="Lazy{T}"/> 里进行，阻塞在这里等于让所有等着字体的线程一起永远等下去。
    /// 所以先把路径解析到最终目标，只看那个目标：它必须是一个存在的普通文件（不是目录），大小至少是一个字体头；
    /// 管道、套接字、字符与块设备报告的大小都是 0，在打开之前就被拒绝。之后打开的也是这个目标本身，而不是链接。
    /// 只看链接自己的大小（链接文本的长度）挡不住指向管道的链接。
    /// </para>
    /// <para>
    /// 剩下的缝隙是检查与打开之间目标被换掉（需要对字体目录有写权限，并赢下这个竞争）；.NET 没有不阻塞地打开文件、
    /// 再判断文件类型的托管 API，这一点无法在不用平台调用的前提下完全消除。
    /// </para>
    /// </remarks>
    /// <exception cref="FontFormatException">目标不是普通文件，或比字体头还短（含管道、设备等特殊文件）。</exception>
    /// <exception cref="FileNotFoundException">文件或链接的目标不存在。</exception>
    /// <exception cref="IOException">链接成环等无法解析的情况。</exception>
    public static FontSourceReader OpenFile(string path)
    {
        var target = ResolveFinalTarget(path);
        if (target.Length < SfntHeader.OffsetTableSize)
        {
            throw new FontFormatException($"Font file '{path}' is {target.Length} bytes, too short to be a font.");
        }

        path = target.FullName;
        var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return new FontSourceReader(handle);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 把路径解析成它最终指向的普通文件（不是链接就是它自己）。
    /// </summary>
    private static FileInfo ResolveFinalTarget(string path)
    {
        var info = new FileInfo(path);
        if (info.LinkTarget is not null)
        {
            info = info.ResolveLinkTarget(returnFinalTarget: true) as FileInfo
                ?? throw new FileNotFoundException($"The link '{path}' could not be resolved.", path);
        }

        if (!info.Exists)
        {
            // FileInfo.Exists 对目录同样是 false：区分开来，目录不是「找不到」，而是「不是字体文件」。
            if (Directory.Exists(info.FullName))
            {
                throw new FontFormatException($"'{path}' is a directory, not a font file.");
            }

            throw new FileNotFoundException($"Font file '{path}' does not exist.", path);
        }

        return info;
    }

    /// <summary>
    /// 读 [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="count"/>) 这一段。
    /// </summary>
    /// <exception cref="FontFormatException">这一段不在来源之内，或文件在读的过程中变短了。</exception>
    public byte[] Read(long offset, int count)
    {
        if (offset < 0 || count < 0 || offset > Length || count > Length - offset)
        {
            throw new FontFormatException($"The font data is truncated: reading {count} bytes at offset {offset} of {Length} bytes.");
        }

        var buffer = new byte[count];
        if (_bytes is not null)
        {
            Array.Copy(_bytes, offset, buffer, 0, count);
            return buffer;
        }

        // 定位读取可能一次读不满；每一轮至少前进一个字节，读到 0 说明文件被截短，立即失败而不是原地空转。
        var filled = 0;
        while (filled < count)
        {
            var read = RandomAccess.Read(_handle!, buffer.AsSpan(filled), offset + filled);
            if (read <= 0)
            {
                throw new FontFormatException($"The font file became shorter while it was being read (expected {count} bytes at offset {offset}).");
            }

            filled += read;
        }

        return buffer;
    }

    /// <inheritdoc />
    public void Dispose() => _handle?.Dispose();
}
