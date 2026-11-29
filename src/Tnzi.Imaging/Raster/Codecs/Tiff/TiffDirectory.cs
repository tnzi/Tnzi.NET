namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 第一个 IFD（图像文件目录，TIFF 6.0 第 2 节）里解码器要读的那些字段。
/// </summary>
/// <remarks>
/// <para>
/// 只读第一个 IFD：多页文件（传真件常见）的后续页、SubIFD 一概不碰。下一页的偏移不读，
/// 所以 IFD 链再长、再成环，也不会多走一步。
/// </para>
/// <para>
/// 解析时的每一道检查各防一类攻击：
/// </para>
/// <list type="bullet">
/// <item>条目数先与剩余字节（每条 12 字节）比，再与 <see cref="MaxEntries"/> 比：声明的条目数不能让解析
/// 读到文件之外，也不能让一个小文件换来大量循环。</item>
/// <item>「个数 × 类型宽度」用 64 位算，不会溢出成一个小数再通过检查；取值偏移与长度一起和文件长度比。</item>
/// <item>只有解码器认得的标签（<see cref="TiffTag.IsKnown"/>）才校验与记录；其余标签连偏移都不看，
/// 它们写坏了也不影响解码。</item>
/// <item>同一个标签出现多次时<b>第一次的生效</b>，后面的忽略（与 libtiff 的做法一致）：
/// 不会出现「校验时看的是一个值、使用时读的是另一个值」。</item>
/// </list>
/// </remarks>
internal readonly ref struct TiffDirectory
{
    /// <summary>一个 IFD 条目的字节数：标签 2 + 类型 2 + 个数 4 + 取值或偏移 4。</summary>
    public const int EntrySize = 12;

    /// <summary>
    /// 条目数上限。规范允许 65535，真实文件不过几十个；上限挡住的是用条目数拖慢解析的文件。
    /// </summary>
    public const int MaxEntries = 4096;

    /// <summary>不超过这个字节数的取值直接存在条目的最后四个字节里。</summary>
    private const int InlineValueSize = 4;

    /// <summary>条目里「个数」字段的位置。</summary>
    private const int CountOffset = 4;

    /// <summary>条目里「取值或偏移」字段的位置。</summary>
    private const int ValueOffsetPosition = 8;

    private readonly ReadOnlySpan<byte> _data;
    private readonly Dictionary<ushort, TiffField> _fields;

    private TiffDirectory(ReadOnlySpan<byte> data, TiffByteOrder byteOrder, Dictionary<ushort, TiffField> fields)
    {
        _data = data;
        ByteOrder = byteOrder;
        _fields = fields;
    }

    /// <summary>字节序。</summary>
    public TiffByteOrder ByteOrder { get; }

    /// <summary>
    /// 读文件头指向的第一个 IFD。
    /// </summary>
    /// <exception cref="InvalidImageContentException">条目数超出文件或上限，或者某个要读的字段越界、类型不对。</exception>
    public static TiffDirectory Read(ReadOnlySpan<byte> data, TiffHeader header)
    {
        var order = header.ByteOrder;
        var position = header.FirstIfdOffset;
        int count = order.UInt16(data, position);
        position += 2;

        // 条目数由文件声明：先确认这么多条目真的在文件里，再确认不超过上限，然后才开始循环。
        var available = (data.Length - position) / EntrySize;
        if (count > available)
        {
            throw new InvalidImageContentException($"The TIFF directory declares {count} entries but the file only has room for {available}.");
        }

        if (count > MaxEntries)
        {
            throw new InvalidImageContentException($"The TIFF directory declares {count} entries; at most {MaxEntries} are accepted.");
        }

        var fields = new Dictionary<ushort, TiffField>();
        for (var i = 0; i < count; i++, position += EntrySize)
        {
            var tag = order.UInt16(data, position);
            if (!TiffTag.IsKnown(tag) || fields.ContainsKey(tag))
            {
                continue;
            }

            var field = ReadField(data, order, position, tag);
            if (field is { } value)
            {
                fields.Add(tag, value);
            }
        }

        return new TiffDirectory(data, order, fields);
    }

    /// <summary>这个标签有没有出现。</summary>
    public bool Contains(ushort tag) => _fields.ContainsKey(tag);

    /// <summary>取一个字段；没有返回 null。</summary>
    public TiffField? Find(ushort tag) => _fields.TryGetValue(tag, out var field) ? field : null;

    /// <summary>
    /// 一个标量标签的值（多值标签取第一个）；没有这个标签时返回 <paramref name="defaultValue"/>。
    /// </summary>
    public uint GetScalar(ushort tag, uint defaultValue) =>
        _fields.TryGetValue(tag, out var field) ? field.ReadUInt(_data, ByteOrder, 0) : defaultValue;

    /// <summary>读一个字段的第 <paramref name="index"/> 个值。</summary>
    public uint ReadValue(TiffField field, int index) => field.ReadUInt(_data, ByteOrder, index);

    /// <summary>
    /// 校验并记录一个解码器要读的条目；个数为 0 的条目当作不存在。
    /// </summary>
    private static TiffField? ReadField(ReadOnlySpan<byte> data, TiffByteOrder order, int entry, ushort tag)
    {
        var type = order.UInt16(data, entry + 2);
        var count = order.UInt32(data, entry + CountOffset);
        if (count == 0)
        {
            return null;
        }

        // 解码器读的标签全是无符号整数；别的类型（ASCII、RATIONAL、浮点）在这些标签上没有意义。
        if (!TiffField.IsUnsignedInteger(type))
        {
            throw new InvalidImageContentException($"TIFF tag {tag} has field type {type}; an unsigned integer type was expected.");
        }

        // 64 位乘法：count 最大 2^32 - 1，乘以 4 不会溢出，也就不会绕回一个能通过检查的小数。
        var size = (long)count * TiffField.TypeSize(type);
        long valueOffset = size <= InlineValueSize ? entry + ValueOffsetPosition : order.UInt32(data, entry + ValueOffsetPosition);
        if (valueOffset + size > data.Length)
        {
            throw new InvalidImageContentException($"The values of TIFF tag {tag} ({count} x {TiffField.TypeSize(type)} bytes at offset {valueOffset}) extend past the end of the file.");
        }

        return new TiffField(type, (int)count, (int)valueOffset);
    }
}
