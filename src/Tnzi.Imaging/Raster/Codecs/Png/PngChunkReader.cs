namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 顺序读出 PNG 的块（PNG 规范第 5.3 节：长度、类型、数据、CRC）。
/// </summary>
/// <remarks>
/// <para>
/// 每个块的长度先与剩余输入比较再切片：声明的长度跑出文件末尾就是损坏，
/// 不会按声明的长度去分配或读取（ImageSharp 3.2.0 回补的「扫描行长度溢出」与之同类）。
/// 每读一个块位置严格前进至少 12 个字节，所以遍历次数不超过输入长度的十二分之一。
/// </para>
/// <para>
/// 关键块（类型首字母大写）校验 CRC，不符即拒绝：关键块决定像素怎么解，一个比特的损坏就可能改掉尺寸或调色板。
/// 辅助块在这里不校验，记录的 CRC 随块返回，由用到它内容的调用方检查（见 <see cref="PngChunk.CrcMatches"/>）。
/// </para>
/// </remarks>
internal ref struct PngChunkReader
{
    /// <summary>长度字段、类型字段与 CRC 各 4 个字节（第 5.3 节）。</summary>
    private const int FieldLength = 4;

    /// <summary>一个块除数据之外的开销：长度 + 类型 + CRC。</summary>
    private const int Overhead = 3 * FieldLength;

    /// <summary>规范规定块长度不超过 2^31-1（第 5.3 节）。</summary>
    private const uint MaxChunkLength = int.MaxValue;

    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    /// <summary>
    /// 从签名之后开始读。
    /// </summary>
    /// <param name="data">整份文件（调用方已确认签名）。</param>
    /// <param name="start">第一个块的偏移（签名长度）。</param>
    public PngChunkReader(ReadOnlySpan<byte> data, int start)
    {
        _data = data;
        _position = start;
    }

    /// <summary>
    /// 读下一个块。
    /// </summary>
    /// <exception cref="InvalidImageContentException">输入已到末尾、长度越界、类型不合法或关键块 CRC 不符。</exception>
    public PngChunk Next()
    {
        var remaining = _data.Length - _position;
        if (remaining < Overhead)
        {
            throw new InvalidImageContentException("The PNG file is truncated: it ends before the IEND chunk.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(_data[_position..]);
        if (length > MaxChunkLength || length > (uint)(remaining - Overhead))
        {
            throw new InvalidImageContentException($"A PNG chunk declares {length} bytes of data but only {remaining - Overhead} bytes remain in the file.");
        }

        var typeBytes = _data.Slice(_position + FieldLength, FieldLength);
        var type = BinaryPrimitives.ReadUInt32BigEndian(typeBytes);
        if (!IsValidType(typeBytes))
        {
            throw new InvalidImageContentException("A PNG chunk type contains bytes that are not ASCII letters.");
        }

        var data = _data.Slice(_position + (2 * FieldLength), (int)length);
        var stored = BinaryPrimitives.ReadUInt32BigEndian(_data[(_position + (2 * FieldLength) + (int)length)..]);
        if (PngChunkType.IsCritical(type) && Crc32.Compute(typeBytes, data) != stored)
        {
            throw new InvalidImageContentException($"The CRC of the PNG {PngChunkType.ToText(type)} chunk does not match its contents.");
        }

        _position += Overhead + (int)length;
        return new PngChunk(type, data, stored);
    }

    /// <summary>
    /// 剩余的输入是否还装得下一个完整的块（长度字段声明的数据加上 CRC）。
    /// </summary>
    /// <remarks>
    /// 图像数据之后的截断（缺 IEND、最后一个辅助块被截掉）由解码器决定是否容忍，所以要能在不抛异常的情况下先问一声。
    /// </remarks>
    public readonly bool HasCompleteChunk()
    {
        var remaining = _data.Length - _position;
        if (remaining < Overhead)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(_data[_position..]);
        return length <= MaxChunkLength && length <= (uint)(remaining - Overhead);
    }

    /// <summary>块类型的四个字节都必须是 ASCII 字母（第 5.3 节）。</summary>
    private static bool IsValidType(ReadOnlySpan<byte> type)
    {
        foreach (var b in type)
        {
            if (b is not ((>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z')))
            {
                return false;
            }
        }

        return true;
    }
}
