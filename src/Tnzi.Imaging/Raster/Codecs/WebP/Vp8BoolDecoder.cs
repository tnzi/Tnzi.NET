using System.Runtime.CompilerServices;

namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8 的布尔熵解码器（RFC 6386 第 7 节）：按给定概率逐位解出一个分区里的数据。
/// </summary>
/// <remarks>
/// <para>
/// 每个实例只读自己那一个分区 <c>[offset, offset + length)</c>，永远不会读到相邻分区或缓冲区之外：
/// 读到分区末尾之后再要数据时补零（与 libwebp 一致），并置 <see cref="IsPastEnd"/>。
/// 补零让每一次 <see cref="ReadBit"/> 都确定地前进，不存在「读不到就不前进」的循环；
/// 调用方在每个宏块之后检查 <see cref="IsPastEnd"/>，把截断的数据当作损坏拒绝，
/// 所以补进来的零永远不会变成输出。
/// </para>
/// <para>
/// 「越过末尾」的判定时刻与 libwebp 相同：解码窗口里的有效位用完、而分区里已没有字节可补的那一刻
/// （空分区在构造时就算越过）。这样同一份输入在这里与在 libwebp 里被接受或拒绝的结果一致。
/// </para>
/// <para>
/// 状态：<c>_range</c> 是规范里的 range（归一化后在 128-255），<c>_value</c> 是已读入的位，
/// 最高的 8 位构成与 range 比较的窗口，<c>_bits</c> 是窗口下方还缓存着的位数（为负表示要先补字节）。
/// 实例不是线程安全的；每次解码新建自己的实例。
/// </para>
/// </remarks>
internal sealed class Vp8BoolDecoder
{
    /// <summary>一次批量补入的字节数：剩余字节足够时一次读 8 个、用其中 7 个（56 位），窗口加缓存不超过 64 位。</summary>
    private const int BulkBytes = 7;

    /// <summary>批量补入的位数。</summary>
    private const int BulkBits = BulkBytes * 8;

    /// <summary>概率 1/2，用于定长字段与符号位（RFC 6386 第 7.3 节 L(n)）。</summary>
    private const int EvenProbability = 128;

    private readonly byte[] _data;
    private readonly int _end;
    private int _position;
    private ulong _value;
    private int _bits;
    private uint _range;

    /// <summary>
    /// 在 <paramref name="data"/> 的 <c>[offset, offset + length)</c> 上新建一个解码器。
    /// </summary>
    /// <param name="data">整份 VP8 数据。</param>
    /// <param name="offset">分区起点。</param>
    /// <param name="length">分区长度，可以为 0（此时一开始就处于越过末尾的状态）。</param>
    public Vp8BoolDecoder(byte[] data, int offset, int length)
    {
        Check.NotNull(data);
        if (offset < 0 || length < 0 || (long)offset + length > data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "The partition must lie inside the data.");
        }

        _data = data;
        _position = offset;
        _end = offset + length;
        _range = 255;
        _bits = -8;
        Fill();
    }

    /// <summary>
    /// 是否已经需要过分区末尾之后的数据。为真时此后解出的值没有意义，调用方应把数据当作截断拒绝。
    /// </summary>
    public bool IsPastEnd { get; private set; }

    /// <summary>
    /// 按概率 <paramref name="probability"/>/256（该位为 0 的概率）解出一位（RFC 6386 第 7.3 节 read_bool）。
    /// </summary>
    /// <param name="probability">0-255。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ReadBit(int probability)
    {
        if (_bits < 0)
        {
            Fill();
        }

        var split = 1 + (((_range - 1) * (uint)probability) >> 8);
        var window = (uint)(_value >> _bits);
        bool bit;
        if (window >= split)
        {
            _range -= split;
            _value -= (ulong)split << _bits;
            bit = true;
        }
        else
        {
            _range = split;
            bit = false;
        }

        // 归一化：把 range 左移回 128-255，窗口随之下移同样的位数
        var shift = BitOperations.LeadingZeroCount(_range) - 24;
        _range <<= shift;
        _bits -= shift;
        return bit;
    }

    /// <summary>读一个 <paramref name="bitCount"/> 位的无符号定长字段，高位在前（RFC 6386 第 7.3 节 L(n)）。</summary>
    /// <param name="bitCount">位数，1-16。</param>
    public int ReadLiteral(int bitCount)
    {
        var value = 0;
        for (var i = 0; i < bitCount; i++)
        {
            value = (value << 1) | (ReadBit(EvenProbability) ? 1 : 0);
        }

        return value;
    }

    /// <summary>读一个 1 位标志。</summary>
    public bool ReadFlag() => ReadBit(EvenProbability);

    /// <summary>读一个「数值 + 符号位」的字段：先 <paramref name="bitCount"/> 位的绝对值，再一位符号（1 为负）。</summary>
    /// <param name="bitCount">绝对值的位数。</param>
    public int ReadSignedLiteral(int bitCount)
    {
        var magnitude = ReadLiteral(bitCount);
        return ReadFlag() ? -magnitude : magnitude;
    }

    /// <summary>读「标志 + 有符号值」：标志为 0 时得 0（帧头里所有可选的增量字段都是这个形状）。</summary>
    /// <param name="bitCount">绝对值的位数。</param>
    public int ReadOptionalSigned(int bitCount) => ReadFlag() ? ReadSignedLiteral(bitCount) : 0;

    /// <summary>
    /// 往窗口下方补字节：剩余足够时一次补 7 个，否则补 1 个；分区读完后补一个零字节并记下越过末尾。
    /// </summary>
    /// <remarks>
    /// 每次调用都让 <c>_bits</c> 至少增加 8，而一次 <see cref="ReadBit"/> 最多消耗 7 位，
    /// 所以调用一次之后 <c>_bits</c> 必然非负：解码永远不会因为缺数据而停在原地。
    /// </remarks>
    private void Fill()
    {
        if (_end - _position >= sizeof(ulong))
        {
            var chunk = BinaryPrimitives.ReadUInt64BigEndian(_data.AsSpan(_position, sizeof(ulong)));
            _value = (_value << BulkBits) | (chunk >> 8);
            _position += BulkBytes;
            _bits += BulkBits;
        }
        else if (_position < _end)
        {
            _value = (_value << 8) | _data[_position];
            _position++;
            _bits += 8;
        }
        else
        {
            _value <<= 8;
            _bits += 8;
            IsPastEnd = true;
        }
    }
}
