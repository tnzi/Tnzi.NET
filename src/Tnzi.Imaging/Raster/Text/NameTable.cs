namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// name 表里的家族名与风格名（OpenType 规范「name - Naming Table」，名称 ID 1、2、16、17）。
/// </summary>
/// <remarks>
/// <para>
/// 编码只认两种：平台 3（Windows）的 UTF-16BE，优先美式英语（语言 0x409）；平台 1（Macintosh）编码 0 的 Mac Roman。
/// 平台 0（Unicode）同样是 UTF-16BE，排在最后作补充。其余编码（Mac 的中日韩编码等）跳过。
/// </para>
/// <para>
/// 每条记录的偏移与长度都对照表长检查：一条越界的记录只是被跳过，不读到表外，也不让整张表作废。
/// </para>
/// </remarks>
/// <param name="FamilyName">家族名（ID 1）。</param>
/// <param name="SubfamilyName">风格名（ID 2）。</param>
/// <param name="TypographicFamilyName">排版家族名（ID 16）；没有时为 null。</param>
/// <param name="TypographicSubfamilyName">排版风格名（ID 17）；没有时为 null。</param>
internal sealed record NameTable(string? FamilyName, string? SubfamilyName, string? TypographicFamilyName, string? TypographicSubfamilyName)
{
    private const int HeaderSize = 6;
    private const int RecordSize = 12;

    private const ushort FamilyNameId = 1;
    private const ushort SubfamilyNameId = 2;
    private const ushort TypographicFamilyNameId = 16;
    private const ushort TypographicSubfamilyNameId = 17;

    private const ushort PlatformUnicode = 0;
    private const ushort PlatformMacintosh = 1;
    private const ushort PlatformWindows = 3;

    private const ushort MacEncodingRoman = 0;
    private const ushort MacLanguageEnglish = 0;
    private const ushort WindowsEncodingSymbol = 0;
    private const ushort WindowsEncodingUnicodeBmp = 1;
    private const ushort WindowsEncodingUnicodeFull = 10;
    private const ushort WindowsLanguageEnglishUs = 0x0409;

    /// <summary>Mac Roman 编码 0x80-0xFF 对应的 Unicode 字符（0x00-0x7F 与 ASCII 相同）。</summary>
    private const string MacRomanHigh =
        "\u00C4\u00C5\u00C7\u00C9\u00D1\u00D6\u00DC\u00E1\u00E0\u00E2\u00E4\u00E3\u00E5\u00E7\u00E9\u00E8" +
        "\u00EA\u00EB\u00ED\u00EC\u00EE\u00EF\u00F1\u00F3\u00F2\u00F4\u00F6\u00F5\u00FA\u00F9\u00FB\u00FC" +
        "\u2020\u00B0\u00A2\u00A3\u00A7\u2022\u00B6\u00DF\u00AE\u00A9\u2122\u00B4\u00A8\u2260\u00C6\u00D8" +
        "\u221E\u00B1\u2264\u2265\u00A5\u00B5\u2202\u2211\u220F\u03C0\u222B\u00AA\u00BA\u03A9\u00E6\u00F8" +
        "\u00BF\u00A1\u00AC\u221A\u0192\u2248\u2206\u00AB\u00BB\u2026\u00A0\u00C0\u00C3\u00D5\u0152\u0153" +
        "\u2013\u2014\u201C\u201D\u2018\u2019\u00F7\u25CA\u00FF\u0178\u2044\u20AC\u2039\u203A\uFB01\uFB02" +
        "\u2021\u00B7\u201A\u201E\u2030\u00C2\u00CA\u00C1\u00CB\u00C8\u00CD\u00CE\u00CF\u00CC\u00D3\u00D4" +
        "\uF8FF\u00D2\u00DA\u00DB\u00D9\u0131\u02C6\u02DC\u00AF\u02D8\u02D9\u02DA\u00B8\u02DD\u02DB\u02C7";

    /// <summary>
    /// 解析 name 表。
    /// </summary>
    /// <exception cref="FontFormatException">表头被截断。</exception>
    public static NameTable Read(FontTableReader table)
    {
        var count = table.ReadUInt16(2);
        var storageOffset = table.ReadUInt16(4);

        // 记录数是文件声明的：按表实际能容纳的条数截断，而不是相信它。
        var available = (table.Length - HeaderSize) / RecordSize;
        var recordCount = Math.Min(count, available);

        var best = new (int Score, string? Value)[TypographicSubfamilyNameId + 1];
        for (var i = 0; i < recordCount; i++)
        {
            var at = HeaderSize + ((long)i * RecordSize);
            var nameId = table.ReadUInt16(at + 6);
            if (nameId is not (FamilyNameId or SubfamilyNameId or TypographicFamilyNameId or TypographicSubfamilyNameId))
            {
                continue;
            }

            var platform = table.ReadUInt16(at);
            var encoding = table.ReadUInt16(at + 2);
            var language = table.ReadUInt16(at + 4);
            var score = Score(platform, encoding, language);
            if (score <= best[nameId].Score)
            {
                continue;
            }

            var length = table.ReadUInt16(at + 8);
            var offset = (long)storageOffset + table.ReadUInt16(at + 10);
            if (!table.Contains(offset, length))
            {
                continue;
            }

            var value = Decode(table.ReadBytes(offset, length), platform);
            if (value.Length > 0)
            {
                best[nameId] = (score, value);
            }
        }

        return new NameTable(best[FamilyNameId].Value, best[SubfamilyNameId].Value, best[TypographicFamilyNameId].Value, best[TypographicSubfamilyNameId].Value);
    }

    /// <summary>
    /// 一条记录的优先级：0 表示解不了、不用。
    /// </summary>
    private static int Score(ushort platform, ushort encoding, ushort language) => platform switch
    {
        PlatformWindows when encoding is WindowsEncodingSymbol or WindowsEncodingUnicodeBmp or WindowsEncodingUnicodeFull
            => language == WindowsLanguageEnglishUs ? 5 : 4,
        PlatformMacintosh when encoding == MacEncodingRoman => language == MacLanguageEnglish ? 3 : 2,
        PlatformUnicode => 1,
        _ => 0
    };

    private static string Decode(ReadOnlySpan<byte> bytes, ushort platform)
    {
        string text;
        if (platform == PlatformMacintosh)
        {
            var chars = new char[bytes.Length];
            for (var i = 0; i < bytes.Length; i++)
            {
                var b = bytes[i];
                chars[i] = b < 0x80 ? (char)b : MacRomanHigh[b - 0x80];
            }

            text = new string(chars);
        }
        else
        {
            text = Encoding.BigEndianUnicode.GetString(bytes);
        }

        return text.Trim().Trim('\0').Trim();
    }
}
