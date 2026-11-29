namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 不载入轮廓、只读描述：列出一个字体文件里每个字面的家族名与风格。
/// </summary>
/// <remarks>
/// 每个字面只按偏移读表目录与三张小表（name、OS/2 的前 100 字节、head 的 54 字节），
/// 扫描一个装了几百个字体的目录因此只读几 MB，而不是把所有字体整个读进来。
/// 不是 TrueType 轮廓的字面（CFF 轮廓、只有位图）在这里就被拒绝。
/// </remarks>
internal static class FontFileScanner
{
    /// <summary>
    /// 描述文件里的全部字面。
    /// </summary>
    /// <exception cref="FontFormatException">不是字体、不是 TrueType 轮廓、结构损坏或没有家族名。</exception>
    /// <exception cref="IOException">读文件失败。</exception>
    public static IReadOnlyList<FontFaceDescription> Describe(FontSource source)
    {
        Check.NotNull(source);
        using var reader = source.OpenReader();

        var offsets = SfntHeader.ReadFaceOffsets(reader);
        var faces = new FontFaceDescription[offsets.Length];
        for (var i = 0; i < offsets.Length; i++)
        {
            faces[i] = DescribeFace(reader, offsets[i]);
        }

        return faces;
    }

    private static FontFaceDescription DescribeFace(FontSourceReader reader, long faceOffset)
    {
        var directory = TableDirectory.Read(reader, faceOffset);
        directory.EnsureTrueTypeOutlines();

        var head = HeadTable.Read(ReadTable(reader, directory.Require(TableTags.Head), HeadTable.Size, "head"));

        var nameRecord = directory.Require(TableTags.Naming);
        if (nameRecord.Length > FontLimits.MaxNameTableBytes)
        {
            throw new FontFormatException($"The 'name' table is {nameRecord.Length} bytes; at most {FontLimits.MaxNameTableBytes} are accepted.");
        }

        var names = NameTable.Read(ReadTable(reader, nameRecord, nameRecord.Length, "name"));
        var legacyFamily = names.FamilyName ?? names.TypographicFamilyName
            ?? throw new FontFormatException("The font has no family name.");
        var family = names.TypographicFamilyName ?? legacyFamily;

        var os2 = directory.TryGet(TableTags.Os2, out var os2Record)
            ? Os2Table.Read(ReadTable(reader, os2Record, FontLimits.Os2PrefixBytes, "OS/2"))
            : (Os2Table?)null;

        var isBold = head.IsBold || (os2 is { } o && (o.IsBold || o.WeightClass >= FontFaceDescription.BoldWeightThreshold));
        var weight = os2?.WeightClass ?? (isBold ? FontFaceDescription.BoldWeight : Os2Table.NormalWeight);
        var isItalic = head.IsItalic || os2 is { IsItalic: true };

        return new FontFaceDescription(
            family,
            legacyFamily,
            names.TypographicSubfamilyName ?? names.SubfamilyName,
            weight,
            os2?.WidthClass ?? Os2Table.NormalWidth,
            isBold,
            isItalic,
            faceOffset);
    }

    /// <summary>读一张表的前 <paramref name="maxBytes"/> 个字节（表更短时读整张）。</summary>
    private static FontTableReader ReadTable(FontSourceReader reader, TableRecord record, int maxBytes, string name)
    {
        var bytes = reader.Read(record.Offset, Math.Min(record.Length, maxBytes));
        return new FontTableReader(bytes, 0, bytes.Length, name);
    }
}
