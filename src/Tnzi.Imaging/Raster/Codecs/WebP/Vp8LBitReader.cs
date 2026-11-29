namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8L 无损码流的位读取器：低位在前（RFC 9649 第 3.3 节 <c>ReadBits</c>），按需从字节序列补充 64 位缓冲。
/// </summary>
/// <remarks>
/// <para>
/// ★ 读取越过数据末尾一律抛 <see cref="InvalidImageContentException"/>，而不是像部分实现那样补零继续：
/// 补零会让一个被截断的码流继续「解码」出整幅由零位推出来的像素，解码循环也就失去了「输入耗尽即停止」这一上界。
/// 只有<b>窥视</b>（查前缀码表）可以看到末尾之后的零位，真正<b>消耗</b>的位数绝不超过数据长度。
/// </para>
/// <para>
/// 是 <c>ref struct</c>：它直接持有调用方传入的 span，越界访问必然被运行时拦下，不会读到别处。
/// </para>
/// </remarks>
internal ref struct Vp8LBitReader
{
    /// <summary>缓冲区补充到不少于这么多位就停（留出一次读 32 位的余量）。</summary>
    private const int RefillThreshold = 32;

    private readonly ReadOnlySpan<byte> _data;
    private int _position;
    private ulong _buffer;
    private int _bitCount;

    /// <summary>
    /// 从一段码流的开头开始读。
    /// </summary>
    /// <param name="data">码流字节。</param>
    public Vp8LBitReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
        _buffer = 0;
        _bitCount = 0;
    }

    /// <summary>
    /// 读 <paramref name="count"/> 位（0 到 32），低位在前。
    /// </summary>
    /// <exception cref="InvalidImageContentException">码流在这几位之前就结束了。</exception>
    public uint ReadBits(int count)
    {
        if (_bitCount < count)
        {
            Fill();
            if (_bitCount < count)
            {
                throw Truncated();
            }
        }

        var value = (uint)(_buffer & ((1UL << count) - 1));
        _buffer >>= count;
        _bitCount -= count;
        return value;
    }

    /// <summary>
    /// 窥视接下来的最多 32 位，不消耗（末尾之后的位视为 0）。调用前不必先 <see cref="Fill"/>。
    /// </summary>
    public uint PeekBits()
    {
        if (_bitCount < Vp8LPrefixCode.MaxCodeLength)
        {
            Fill();
        }

        return (uint)_buffer;
    }

    /// <summary>
    /// 消耗 <paramref name="count"/> 位（紧跟在 <see cref="PeekBits"/> 之后用）。
    /// </summary>
    /// <exception cref="InvalidImageContentException">要消耗的位超过了码流末尾。</exception>
    public void Skip(int count)
    {
        if (count > _bitCount)
        {
            throw Truncated();
        }

        _buffer >>= count;
        _bitCount -= count;
    }

    /// <summary>
    /// 把缓冲区补到至少 <see cref="RefillThreshold"/> 位（数据不够时补到数据末尾为止）。
    /// </summary>
    private void Fill()
    {
        if (_bitCount <= RefillThreshold && _position + 4 <= _data.Length)
        {
            _buffer |= (ulong)BinaryPrimitives.ReadUInt32LittleEndian(_data[_position..]) << _bitCount;
            _position += 4;
            _bitCount += 32;
            return;
        }

        while (_bitCount <= 56 && _position < _data.Length)
        {
            _buffer |= (ulong)_data[_position] << _bitCount;
            _position++;
            _bitCount += 8;
        }
    }

    private static InvalidImageContentException Truncated() =>
        new("The WebP lossless bitstream ends before the image is complete.");
}
