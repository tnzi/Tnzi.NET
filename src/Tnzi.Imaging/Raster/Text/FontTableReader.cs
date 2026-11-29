namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 字体数据里一段区间（通常是一张表）的大端读取视图，每一次读取都检查边界。
/// </summary>
/// <remarks>
/// <para>
/// 字体里的偏移与计数全是文件自己声明的。解析器只经这个类型读数据，任何越过区间末尾（或为负）的读取
/// 都变成 <see cref="FontFormatException"/>，而不是数组越界或读到区间外的数据：
/// 一张表的偏移不能把读取引到另一张表、更不能引到文件之外。
/// </para>
/// <para>偏移参数用 <see cref="long"/>：调用方用文件里的 16/32 位字段做加法与乘法时不会先在 int 上溢出。</para>
/// </remarks>
internal readonly struct FontTableReader
{
    private readonly byte[] _data;
    private readonly int _start;

    /// <summary>
    /// 在 <paramref name="data"/> 的 [<paramref name="start"/>, <paramref name="start"/> + <paramref name="length"/>) 上建一个视图。
    /// </summary>
    /// <param name="data">底层数据。</param>
    /// <param name="start">区间起点。</param>
    /// <param name="length">区间长度。</param>
    /// <param name="name">区间名称（表标签），用于异常信息。</param>
    public FontTableReader(byte[] data, long start, long length, string name)
    {
        if (start < 0 || length < 0 || start + length > data.Length)
        {
            throw new FontFormatException($"Font table '{name}' (offset {start}, length {length}) lies outside the font data ({data.Length} bytes).");
        }

        _data = data;
        _start = (int)start;
        Length = (int)length;
        Name = name;
    }

    /// <summary>区间名称（表标签）。</summary>
    public string Name { get; }

    /// <summary>区间长度。</summary>
    public int Length { get; }

    /// <summary>
    /// [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="count"/>) 是否整个落在区间内。
    /// </summary>
    public bool Contains(long offset, long count) => offset >= 0 && count >= 0 && offset <= Length && count <= Length - offset;

    /// <summary>读一个无符号字节。</summary>
    public byte ReadUInt8(long offset)
    {
        Require(offset, 1);
        return _data[_start + (int)offset];
    }

    /// <summary>读一个有符号字节。</summary>
    public sbyte ReadInt8(long offset) => (sbyte)ReadUInt8(offset);

    /// <summary>读一个大端 uint16。</summary>
    public ushort ReadUInt16(long offset)
    {
        Require(offset, 2);
        return BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(_start + (int)offset, 2));
    }

    /// <summary>读一个大端 int16。</summary>
    public short ReadInt16(long offset) => (short)ReadUInt16(offset);

    /// <summary>读一个大端 uint32。</summary>
    public uint ReadUInt32(long offset)
    {
        Require(offset, 4);
        return BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(_start + (int)offset, 4));
    }

    /// <summary>
    /// 读一个 F2DOT14 定点数（2 位整数、14 位小数，组合字形的缩放系数）。
    /// </summary>
    public float ReadF2Dot14(long offset) => ReadInt16(offset) / 16384f;

    /// <summary>取区间里的一段字节。</summary>
    public ReadOnlySpan<byte> ReadBytes(long offset, int count)
    {
        Require(offset, count);
        return _data.AsSpan(_start + (int)offset, count);
    }

    /// <summary>
    /// 在本区间内再切一个子区间（例如 glyf 表里的一个字形）。
    /// </summary>
    public FontTableReader Slice(long offset, long length, string name)
    {
        Require(offset, length);
        return new FontTableReader(_data, _start + offset, length, name);
    }

    private void Require(long offset, long count)
    {
        if (!Contains(offset, count))
        {
            throw new FontFormatException($"Font table '{Name}' is truncated: reading {count} bytes at offset {offset} of a {Length}-byte table.");
        }
    }
}
