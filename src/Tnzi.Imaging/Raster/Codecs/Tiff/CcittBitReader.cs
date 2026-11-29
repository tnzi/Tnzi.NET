namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 传真数据的位读取器：高位在前（FillOrder = 2 的数据已在外面反转过）。
/// </summary>
/// <remarks>
/// 读到末尾之后再 <see cref="Peek"/> 得到的是 0 位，但 <see cref="Remaining"/> 如实反映还剩多少：
/// 解码器在消耗一个码之前先比较码长与剩余位数，截断的码当作数据结束，不会读到缓冲区之外。
/// </remarks>
internal ref struct CcittBitReader
{
    /// <summary><see cref="Peek"/> 一次最多看的位数。</summary>
    public const int MaxPeekBits = 24;

    private readonly ReadOnlySpan<byte> _data;
    private readonly long _length;
    private long _position;

    /// <summary>
    /// 在一个条带 / 分块的压缩数据上新建读取器。
    /// </summary>
    public CcittBitReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _length = (long)data.Length * 8;
        _position = 0;
    }

    /// <summary>还剩多少位。</summary>
    public readonly long Remaining => _length - _position;

    /// <summary>是否已经读完。</summary>
    public readonly bool IsAtEnd => _position >= _length;

    /// <summary>
    /// 看接下来的 <paramref name="count"/> 位（1..<see cref="MaxPeekBits"/>），不消耗；超出末尾的部分是 0。
    /// </summary>
    public readonly int Peek(int count)
    {
        var index = _position >> 3;
        uint window = 0;
        for (var k = 0; k < 4; k++)
        {
            var at = index + k;
            window = (window << 8) | (at < _data.Length ? _data[(int)at] : 0u);
        }

        var shift = 32 - (int)(_position & 7) - count;
        return (int)((window >> shift) & ((1u << count) - 1));
    }

    /// <summary>消耗 <paramref name="count"/> 位（调用方已确认不超过 <see cref="Remaining"/>）。</summary>
    public void Skip(int count) => _position += count;

    /// <summary>跳到下一个字节边界（改进霍夫曼编码每行从字节边界开始）。</summary>
    public void AlignToByte() => _position = Math.Min(_length, (_position + 7) & ~7L);
}
