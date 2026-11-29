namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 熵编码数据的位读取器（ITU-T T.81 F.2.2.5）：高位在前，去掉 <c>FF 00</c> 的填充，遇到标记就停。
/// </summary>
/// <remarks>
/// <para>
/// 遇到标记或数据结尾之后，读取器不再前进，后续读取一律补 0 位，并记下 <see cref="IsExhausted"/>。
/// 扫描解码器据此停止解码这一段（截断的文件剩下的块按全 0 系数处理），而不是在一个永远读不到数据的位置上空转：
/// 读取器的位置只增不减，每读一个字节就前进至少一个字节，总工作量以输入长度为界。
/// </para>
/// <para>
/// 是 <c>ref struct</c>：它直接引用调用方传进来的整份文件，不复制、不分配。
/// </para>
/// </remarks>
internal ref struct JpegBitReader
{
    /// <summary>位缓冲区的容量（位）。</summary>
    private const int BufferBits = 64;

    /// <summary>缓冲区里少于这么多位时补字节：保证一次补齐之后至少有 57 位可用，够任何一次 16 位的窥视。</summary>
    private const int RefillThreshold = BufferBits - 8;

    private readonly ReadOnlySpan<byte> _data;
    private int _position;
    private ulong _bits;
    private int _bitCount;
    private bool _atMarker;

    /// <summary>
    /// 从 <paramref name="start"/> 开始读熵编码数据。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="start">熵编码数据的第一个字节（SOS 段之后）。</param>
    public JpegBitReader(ReadOnlySpan<byte> data, int start)
    {
        _data = data;
        _position = start;
    }

    /// <summary>下一个还没读进缓冲区的字节的位置（停在标记上时就是标记的 <c>0xFF</c>）。</summary>
    public readonly int Position => _position;

    /// <summary>
    /// 是否已经用到了补出来的 0 位：数据在这一段里提前结束了（截断，或者在不该出现标记的地方出现了标记）。
    /// </summary>
    public bool IsExhausted { get; private set; }

    /// <summary>
    /// 丢掉缓冲区里剩下的位、清除「已耗尽」与「停在标记上」的状态，从 <paramref name="position"/> 继续读（重启标记之后）。
    /// </summary>
    public void Restart(int position)
    {
        _position = position;
        _bits = 0;
        _bitCount = 0;
        _atMarker = false;
        IsExhausted = false;
    }

    /// <summary>窥视接下来的 <paramref name="count"/> 位（1-16），不消耗。</summary>
    public int PeekBits(int count)
    {
        if (_bitCount < count)
        {
            Fill();
        }

        return (int)(_bits >> (BufferBits - count));
    }

    /// <summary>消耗 <paramref name="count"/> 位；缓冲区里不够时把差额记作补出来的 0 位。</summary>
    public void SkipBits(int count)
    {
        if (count > _bitCount)
        {
            IsExhausted = true;
            _bits = 0;
            _bitCount = 0;
            return;
        }

        _bits <<= count;
        _bitCount -= count;
    }

    /// <summary>读 <paramref name="count"/> 位（0-16）作为无符号数。</summary>
    public int ReadBits(int count)
    {
        if (count == 0)
        {
            return 0;
        }

        var value = PeekBits(count);
        SkipBits(count);
        return value;
    }

    /// <summary>读一位。</summary>
    public int ReadBit() => ReadBits(1);

    /// <summary>
    /// 读 <paramref name="size"/> 位并按 F.2.2.1 的 EXTEND 过程还原有符号值（DC 差值与 AC 系数的幅值编码）。
    /// </summary>
    public int ReceiveExtend(int size)
    {
        if (size == 0)
        {
            return 0;
        }

        var value = ReadBits(size);
        return value < 1 << (size - 1) ? value - (1 << size) + 1 : value;
    }

    /// <summary>
    /// 把字节补进缓冲区，直到够用或者遇到标记 / 数据结尾。
    /// </summary>
    /// <remarks>
    /// <c>FF 00</c> 是一个数据字节 0xFF；<c>FF FF ...</c> 是标记之前的填充（B.1.1.2），跳过；
    /// <c>FF</c> 后跟其它字节是标记：停在它的 <c>0xFF</c> 上，之后只补 0 位。
    /// </remarks>
    private void Fill()
    {
        while (_bitCount <= RefillThreshold && !_atMarker)
        {
            if (_position >= _data.Length)
            {
                _atMarker = true;
                return;
            }

            var value = _data[_position];
            if (value == JpegMarker.Prefix)
            {
                var next = _position + 1;
                while (next < _data.Length && _data[next] == JpegMarker.Prefix)
                {
                    next++;
                }

                if (next >= _data.Length || _data[next] != JpegMarker.Stuffing)
                {
                    // 一个标记（或者文件在 0xFF 之后结束）：停在最后一个 0xFF 上，留给调用方处理
                    _position = next - 1;
                    _atMarker = true;
                    return;
                }

                _position = next + 1;
            }
            else
            {
                _position++;
            }

            _bits |= (ulong)value << (RefillThreshold - _bitCount);
            _bitCount += 8;
        }
    }
}
