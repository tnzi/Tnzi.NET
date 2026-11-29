namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 在文件的一段区域里依次读 RIFF 块（块头 8 字节：FourCC + 32 位小端长度，内容按偶数补齐，RFC 9649 第 2.3 节）。
/// </summary>
/// <remarks>
/// ★ 每个块的长度都按<b>区域内剩余的字节</b>校验，越界即损坏：长度字段是 32 位的，不校验的话一个
/// 0xFFFFFFFF 就能让切片越界或让偏移溢出。每次读取至少前进 8 字节，所以遍历次数不超过区域长度的 1/8。
/// </remarks>
internal ref struct WebPChunkReader
{
    /// <summary>块头长度。</summary>
    public const int HeaderLength = 8;

    private readonly ReadOnlySpan<byte> _data;
    private readonly int _end;
    private long _position;

    /// <summary>
    /// 在 <paramref name="data"/> 的 [<paramref name="start"/>, <paramref name="end"/>) 区域里读块。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="start">区域起点。</param>
    /// <param name="end">区域终点（不含），不超过文件长度。</param>
    public WebPChunkReader(ReadOnlySpan<byte> data, int start, int end)
    {
        _data = data;
        _position = start;
        _end = end;
    }

    /// <summary>
    /// 读下一个块；区域已经读完时返回 false。
    /// </summary>
    /// <exception cref="InvalidImageContentException">块头不完整，或块长度越过区域末尾。</exception>
    public bool TryReadNext(out WebPChunk chunk)
    {
        chunk = default;
        if (_position >= _end)
        {
            return false;
        }

        var remaining = _end - _position;
        if (remaining < HeaderLength)
        {
            throw new InvalidImageContentException("The WebP file ends inside a chunk header.");
        }

        var start = (int)_position;
        var fourCC = BinaryPrimitives.ReadUInt32LittleEndian(_data[start..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(_data[(start + 4)..]);
        if (length > remaining - HeaderLength)
        {
            throw new InvalidImageContentException(
                $"The WebP chunk '{WebPFourCC.ToText(fourCC)}' declares {length} bytes but only {remaining - HeaderLength} remain.");
        }

        chunk = new WebPChunk(fourCC, start + HeaderLength, (int)length);

        // 补齐字节可能正好缺在文件末尾，这时下一次读取直接返回 false
        _position = start + HeaderLength + (long)length + (length & 1);
        return true;
    }
}
