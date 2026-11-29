namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// ITU-T T.4 的码表（表 2 终止码、表 3 组合码与扩展组合码、表 4 二维模式码），以及由它们生成的查找表。
/// </summary>
/// <remarks>
/// <para>
/// 码字按规范原样写成 0/1 字符串，启动时一次性展开成以「接下来 13 位」为下标的查找表（白、黑各 8192 项）
/// 和以「接下来 7 位」为下标的二维模式表（128 项）。表是只读的静态数组，线程间共享安全。
/// </para>
/// <para>
/// 查找表项的编码：低 12 位是游程长度（最大 2560），第 12-13 位是种类（<see cref="KindTerminating"/>、
/// <see cref="KindMakeup"/>），第 16 位起是码长；0 表示这 13 位不是任何合法码字的前缀。
/// EOL（000000000001）不进表：调用方看到连续 11 个 0 就按 EOL 处理。
/// </para>
/// </remarks>
internal static class CcittCodeTables
{
    /// <summary>游程查找表的下标位数：最长的码（黑色组合码）是 13 位。</summary>
    public const int RunLookupBits = 13;

    /// <summary>二维模式查找表的下标位数：最长的模式码（VR3 / VL3 与扩展码前缀）是 7 位。</summary>
    public const int ModeLookupBits = 7;

    /// <summary>EOL 的前导零个数（T.4 第 4.1.2 节：000000000001）。</summary>
    public const int EolZeroBits = 11;

    /// <summary>终止码：游程 0-63，之后换颜色。</summary>
    public const int KindTerminating = 1;

    /// <summary>组合码：游程 64 的倍数，之后还要跟同色的组合码或终止码。</summary>
    public const int KindMakeup = 2;

    /// <summary>模式：通过（P）。</summary>
    public const int ModePass = 1;

    /// <summary>模式：水平（H），后面跟两个一维游程。</summary>
    public const int ModeHorizontal = 2;

    /// <summary>模式：垂直（V），a1 相对 b1 的偏移见查找表项的 <see cref="ModeDelta"/>。</summary>
    public const int ModeVertical = 3;

    /// <summary>模式：扩展码（0000001xxx，用于非压缩模式），不支持。</summary>
    public const int ModeExtension = 4;

    /// <summary>白色游程查找表。</summary>
    public static readonly int[] White = BuildRunTable(WhiteTerminating(), WhiteMakeup());

    /// <summary>黑色游程查找表。</summary>
    public static readonly int[] Black = BuildRunTable(BlackTerminating(), BlackMakeup());

    /// <summary>二维模式查找表：低 4 位是模式，第 4-7 位是 a1 - b1 + 3，第 8 位起是码长。</summary>
    public static readonly int[] Modes = BuildModeTable();

    /// <summary>查找表项里的游程长度。</summary>
    public static int RunLength(int entry) => entry & 0xFFF;

    /// <summary>查找表项里的种类。</summary>
    public static int RunKind(int entry) => (entry >> 12) & 0x3;

    /// <summary>查找表项里的码长。</summary>
    public static int RunCodeLength(int entry) => entry >> 16;

    /// <summary>模式表项里的模式。</summary>
    public static int Mode(int entry) => entry & 0xF;

    /// <summary>模式表项里垂直模式的偏移 a1 - b1（-3..3）。</summary>
    public static int ModeDelta(int entry) => ((entry >> 4) & 0xF) - 3;

    /// <summary>模式表项里的码长。</summary>
    public static int ModeCodeLength(int entry) => entry >> 8;

    /// <summary>T.4 表 2，白色终止码（游程 0-63）。</summary>
    private static string[] WhiteTerminating() =>
    [
        "00110101", "000111", "0111", "1000", "1011", "1100", "1110", "1111",
        "10011", "10100", "00111", "01000", "001000", "000011", "110100", "110101",
        "101010", "101011", "0100111", "0001100", "0001000", "0010111", "0000011", "0000100",
        "0101000", "0101011", "0010011", "0100100", "0011000", "00000010", "00000011", "00011010",
        "00011011", "00010010", "00010011", "00010100", "00010101", "00010110", "00010111", "00101000",
        "00101001", "00101010", "00101011", "00101100", "00101101", "00000100", "00000101", "00001010",
        "00001011", "01010010", "01010011", "01010100", "01010101", "00100100", "00100101", "01011000",
        "01011001", "01011010", "01011011", "01001010", "01001011", "00110010", "00110011", "00110100"
    ];

    /// <summary>T.4 表 3，白色组合码（游程 64、128 … 1728）。</summary>
    private static string[] WhiteMakeup() =>
    [
        "11011", "10010", "010111", "0110111", "00110110", "00110111", "01100100", "01100101",
        "01101000", "01100111", "011001100", "011001101", "011010010", "011010011", "011010100", "011010101",
        "011010110", "011010111", "011011000", "011011001", "011011010", "011011011", "010011000", "010011001",
        "010011010", "011000", "010011011"
    ];

    /// <summary>T.4 表 2，黑色终止码（游程 0-63）。</summary>
    private static string[] BlackTerminating() =>
    [
        "0000110111", "010", "11", "10", "011", "0011", "0010", "00011",
        "000101", "000100", "0000100", "0000101", "0000111", "00000100", "00000111", "000011000",
        "0000010111", "0000011000", "0000001000", "00001100111", "00001101000", "00001101100", "00000110111", "00000101000",
        "00000010111", "00000011000", "000011001010", "000011001011", "000011001100", "000011001101", "000001101000", "000001101001",
        "000001101010", "000001101011", "000011010010", "000011010011", "000011010100", "000011010101", "000011010110", "000011010111",
        "000001101100", "000001101101", "000011011010", "000011011011", "000001010100", "000001010101", "000001010110", "000001010111",
        "000001100100", "000001100101", "000001010010", "000001010011", "000000100100", "000000110111", "000000111000", "000000100111",
        "000000101000", "000001011000", "000001011001", "000000101011", "000000101100", "000001011010", "000001100110", "000001100111"
    ];

    /// <summary>T.4 表 3，黑色组合码（游程 64、128 … 1728）。</summary>
    private static string[] BlackMakeup() =>
    [
        "0000001111", "000011001000", "000011001001", "000001011011", "000000110011", "000000110100", "000000110101", "0000001101100",
        "0000001101101", "0000001001010", "0000001001011", "0000001001100", "0000001001101", "0000001110010", "0000001110011", "0000001110100",
        "0000001110101", "0000001110110", "0000001110111", "0000001010010", "0000001010011", "0000001010100", "0000001010101", "0000001011010",
        "0000001011011", "0000001100100", "0000001100101"
    ];

    /// <summary>T.4 表 3 的扩展组合码（游程 1792、1856 … 2560，黑白共用）。</summary>
    private static string[] ExtendedMakeup() =>
    [
        "00000001000", "00000001100", "00000001101", "000000010010", "000000010011", "000000010100", "000000010101",
        "000000010110", "000000010111", "000000011100", "000000011101", "000000011110", "000000011111"
    ];

    /// <summary>组合码的游程步长。</summary>
    private const int MakeupStep = 64;

    /// <summary>扩展组合码的第一个游程。</summary>
    private const int ExtendedMakeupFirst = 1792;

    private static int[] BuildRunTable(string[] terminating, string[] makeup)
    {
        var table = new int[1 << RunLookupBits];
        for (var run = 0; run < terminating.Length; run++)
        {
            Fill(table, terminating[run], run, KindTerminating);
        }

        for (var i = 0; i < makeup.Length; i++)
        {
            Fill(table, makeup[i], (i + 1) * MakeupStep, KindMakeup);
        }

        var extended = ExtendedMakeup();
        for (var i = 0; i < extended.Length; i++)
        {
            Fill(table, extended[i], ExtendedMakeupFirst + (i * MakeupStep), KindMakeup);
        }

        return table;
    }

    /// <summary>把一个码字展开到所有以它为前缀的下标上；码表是无前缀的，重叠说明表写错了。</summary>
    private static void Fill(int[] table, string code, int run, int kind)
    {
        var entry = run | (kind << 12) | (code.Length << 16);
        FillPrefix(table, RunLookupBits, code, entry);
    }

    private static int[] BuildModeTable()
    {
        var table = new int[1 << ModeLookupBits];
        FillPrefix(table, ModeLookupBits, "0001", Pack(ModePass, 0, 4));
        FillPrefix(table, ModeLookupBits, "001", Pack(ModeHorizontal, 0, 3));
        FillPrefix(table, ModeLookupBits, "1", Pack(ModeVertical, 0, 1));
        FillPrefix(table, ModeLookupBits, "011", Pack(ModeVertical, 1, 3));
        FillPrefix(table, ModeLookupBits, "000011", Pack(ModeVertical, 2, 6));
        FillPrefix(table, ModeLookupBits, "0000011", Pack(ModeVertical, 3, 7));
        FillPrefix(table, ModeLookupBits, "010", Pack(ModeVertical, -1, 3));
        FillPrefix(table, ModeLookupBits, "000010", Pack(ModeVertical, -2, 6));
        FillPrefix(table, ModeLookupBits, "0000010", Pack(ModeVertical, -3, 7));
        FillPrefix(table, ModeLookupBits, "0000001", Pack(ModeExtension, 0, 7));
        return table;

        static int Pack(int mode, int delta, int length) => mode | ((delta + 3) << 4) | (length << 8);
    }

    private static void FillPrefix(int[] table, int indexBits, string code, int entry)
    {
        var prefix = Convert.ToInt32(code, 2);
        var free = indexBits - code.Length;
        var first = prefix << free;
        for (var i = 0; i < 1 << free; i++)
        {
            if (table[first + i] != 0)
            {
                throw new InvalidOperationException($"CCITT code {code} overlaps another code.");
            }

            table[first + i] = entry;
        }
    }
}
