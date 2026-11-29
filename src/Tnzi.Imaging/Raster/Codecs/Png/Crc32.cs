namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// PNG 块校验用的 CRC-32（PNG 规范第 5.5 节与附录 D：ISO 3309 / ITU-T V.42 多项式，反射形式）。
/// </summary>
/// <remarks>
/// 自己实现而不引用 System.IO.Hashing：一张 256 项的表就够了，不值得为此给框架多加一个包依赖。
/// 表在类型初始化时建好后只读，并发调用安全。
/// </remarks>
internal static class Crc32
{
    /// <summary>生成多项式 x^32 + x^26 + ... + 1 的反射表示（PNG 规范附录 D）。</summary>
    private const uint Polynomial = 0xEDB88320u;

    /// <summary>寄存器初值，也是最后异或的掩码（全 1）。</summary>
    private const uint InitialValue = 0xFFFFFFFFu;

    private const int TableSize = 256;

    private static readonly uint[] Table = BuildTable();

    /// <summary>
    /// 一段字节的 CRC。
    /// </summary>
    public static uint Compute(ReadOnlySpan<byte> data) => Finish(Update(Start(), data));

    /// <summary>
    /// 连续两段字节（PNG 的块类型与块数据）合起来的 CRC，不必先拼到一起。
    /// </summary>
    public static uint Compute(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second) => Finish(Update(Update(Start(), first), second));

    /// <summary>增量计算的起始寄存器值。</summary>
    public static uint Start() => InitialValue;

    /// <summary>
    /// 把一段字节累加进寄存器。
    /// </summary>
    /// <param name="crc">当前寄存器值（来自 <see cref="Start"/> 或上一次 <see cref="Update"/>）。</param>
    /// <param name="data">新的字节。</param>
    public static uint Update(uint crc, ReadOnlySpan<byte> data)
    {
        var table = Table;
        foreach (var b in data)
        {
            crc = table[(int)((crc ^ b) & 0xFF)] ^ (crc >> 8);
        }

        return crc;
    }

    /// <summary>寄存器值转成最终的 CRC。</summary>
    public static uint Finish(uint crc) => crc ^ InitialValue;

    private static uint[] BuildTable()
    {
        var table = new uint[TableSize];
        for (uint n = 0; n < TableSize; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? Polynomial ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
