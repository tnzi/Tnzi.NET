namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8L 码流的位写入器：低位在前，与 <see cref="Vp8LBitReader"/> 互逆。
/// </summary>
internal sealed class Vp8LBitWriter
{
    private byte[] _buffer;
    private int _length;
    private ulong _accumulator;
    private int _bitCount;

    /// <summary>
    /// 新建一个写入器。
    /// </summary>
    /// <param name="capacity">预估的字节数。</param>
    public Vp8LBitWriter(int capacity = 4096)
    {
        _buffer = new byte[Math.Max(16, capacity)];
    }

    /// <summary>
    /// 写 <paramref name="count"/> 位（0 到 32），低位在前。
    /// </summary>
    public void WriteBits(uint value, int count)
    {
        if (count == 0)
        {
            return;
        }

        _accumulator |= (ulong)(value & (uint)((1UL << count) - 1)) << _bitCount;
        _bitCount += count;
        while (_bitCount >= 8)
        {
            Append((byte)_accumulator);
            _accumulator >>= 8;
            _bitCount -= 8;
        }
    }

    /// <summary>写入的全部字节（最后不满一字节的位用 0 补齐）。</summary>
    public byte[] ToArray()
    {
        var result = new byte[_length + (_bitCount > 0 ? 1 : 0)];
        _buffer.AsSpan(0, _length).CopyTo(result);
        if (_bitCount > 0)
        {
            result[_length] = (byte)_accumulator;
        }

        return result;
    }

    private void Append(byte value)
    {
        if (_length == _buffer.Length)
        {
            Array.Resize(ref _buffer, _buffer.Length * 2);
        }

        _buffer[_length++] = value;
    }
}
