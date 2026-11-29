namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 编码器的输出缓冲区：按字节写标记段，按位写熵编码数据（高位在前，0xFF 之后补 0x00，ITU-T T.81 F.1.2.3）。
/// </summary>
internal sealed class JpegBitWriter
{
    private byte[] _buffer;
    private int _length;
    private ulong _bits;
    private int _bitCount;

    /// <summary>
    /// 初始化一个写入器。
    /// </summary>
    /// <param name="initialCapacity">初始容量（字节），不够时按倍数扩容。</param>
    public JpegBitWriter(int initialCapacity)
    {
        _buffer = new byte[Math.Max(initialCapacity, 1024)];
    }

    /// <summary>写一个字节。</summary>
    public void WriteByte(byte value)
    {
        EnsureCapacity(1);
        _buffer[_length++] = value;
    }

    /// <summary>写一个大端 16 位数（标记段的长度与尺寸字段）。</summary>
    public void WriteUInt16(int value)
    {
        WriteByte((byte)(value >> 8));
        WriteByte((byte)value);
    }

    /// <summary>写一串字节。</summary>
    public void WriteBytes(ReadOnlySpan<byte> bytes)
    {
        EnsureCapacity(bytes.Length);
        bytes.CopyTo(_buffer.AsSpan(_length));
        _length += bytes.Length;
    }

    /// <summary>写一个标记（<c>0xFF</c> 加标记码）。</summary>
    public void WriteMarker(byte marker)
    {
        WriteByte(JpegMarker.Prefix);
        WriteByte(marker);
    }

    /// <summary>
    /// 写熵编码数据的 <paramref name="count"/> 位（0-16），取 <paramref name="value"/> 的低位。
    /// </summary>
    public void WriteBits(int value, int count)
    {
        if (count == 0)
        {
            return;
        }

        _bits = (_bits << count) | ((uint)value & ((1u << count) - 1));
        _bitCount += count;

        while (_bitCount >= 8)
        {
            _bitCount -= 8;
            var output = (byte)(_bits >> _bitCount);
            WriteByte(output);
            if (output == JpegMarker.Prefix)
            {
                // 数据里的 0xFF 后面必须跟 0x00，否则解码器会把它当成标记
                WriteByte(JpegMarker.Stuffing);
            }
        }
    }

    /// <summary>用 1 补齐熵编码数据的最后一个字节（F.1.2.3）。</summary>
    public void FlushBits()
    {
        if (_bitCount > 0)
        {
            WriteBits((1 << (8 - _bitCount)) - 1, 8 - _bitCount);
        }

        _bits = 0;
    }

    /// <summary>写出的全部字节。</summary>
    public byte[] ToArray() => _buffer.AsSpan(0, _length).ToArray();

    private void EnsureCapacity(int extra)
    {
        var needed = (long)_length + extra;
        if (needed <= _buffer.Length)
        {
            return;
        }

        if (needed > Array.MaxLength)
        {
            throw new InvalidOperationException("The encoded JPEG would not fit in a single array.");
        }

        var size = Math.Min(Math.Max((long)_buffer.Length * 2, needed), Array.MaxLength);
        Array.Resize(ref _buffer, (int)size);
    }
}
