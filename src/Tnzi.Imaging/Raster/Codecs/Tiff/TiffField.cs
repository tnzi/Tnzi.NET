namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// IFD 里一个已经校验过的整数字段：类型、个数，以及取值在文件里的位置。
/// </summary>
/// <remarks>
/// 只有解码器会读的标签才会变成 <see cref="TiffField"/>，而构造它的 <see cref="TiffDirectory"/>
/// 已经保证 <c>ValueOffset + Count × 类型宽度</c> 落在文件之内：之后按下标读值不会越过文件末尾，
/// 也不需要先把数组（条带偏移、调色板）复制出来，几千个条带的文件不会因此多分配一份内存。
/// </remarks>
/// <param name="Type">字段类型：BYTE（1）、SHORT（3）或 LONG（4）。</param>
/// <param name="Count">值的个数，至少 1。</param>
/// <param name="ValueOffset">第一个值在文件里的字节偏移（不超过 4 字节的值就在 IFD 条目里）。</param>
internal readonly record struct TiffField(ushort Type, int Count, int ValueOffset)
{
    /// <summary>字段类型 BYTE（TIFF 6.0 第 2 节）。</summary>
    public const ushort TypeByte = 1;

    /// <summary>字段类型 SHORT。</summary>
    public const ushort TypeShort = 3;

    /// <summary>字段类型 LONG。</summary>
    public const ushort TypeLong = 4;

    /// <summary>
    /// 一个值占几个字节；不是 TIFF 6.0 定义的类型返回 0（这种条目整个被忽略，规范要求读者跳过不认识的类型）。
    /// </summary>
    public static int TypeSize(ushort type) => type switch
    {
        1 or 2 or 6 or 7 => 1, // BYTE、ASCII、SBYTE、UNDEFINED
        3 or 8 => 2, // SHORT、SSHORT
        4 or 9 or 11 or 13 => 4, // LONG、SLONG、FLOAT、IFD
        5 or 10 or 12 => 8, // RATIONAL、SRATIONAL、DOUBLE
        _ => 0
    };

    /// <summary>是不是无符号整数类型（解码器读的标签都必须是）。</summary>
    public static bool IsUnsignedInteger(ushort type) => type is TypeByte or TypeShort or TypeLong;

    /// <summary>
    /// 第 <paramref name="index"/> 个值。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="order">字节序。</param>
    /// <param name="index">下标，0 起，必须小于 <see cref="Count"/>。</param>
    public uint ReadUInt(ReadOnlySpan<byte> data, TiffByteOrder order, int index)
    {
        if ((uint)index >= (uint)Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"The field holds {Count} values.");
        }

        return Type switch
        {
            TypeByte => data[ValueOffset + index],
            TypeShort => order.UInt16(data, ValueOffset + (index * 2)),
            _ => order.UInt32(data, ValueOffset + (index * 4))
        };
    }
}
