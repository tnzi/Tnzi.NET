namespace Tnzi.Imaging.Tests;

/// <summary>
/// 测试字体里的一个字形：glyf 表里的原始数据与前进宽度。
/// </summary>
/// <param name="Advance">前进宽度（字体单位）。</param>
/// <param name="Data">glyf 数据（空数组 = 没有轮廓）。</param>
internal sealed record TestGlyph(int Advance, byte[] Data)
{
    /// <summary>没有轮廓的字形（空格）。</summary>
    public static TestGlyph Empty(int advance) => new(advance, []);

    /// <summary>
    /// 简单字形：每条轮廓是一串 (x, y, 在曲线上)。标志用短向量、「与上一个相同」与重复计数压缩，
    /// 覆盖解析器的各条分支；可以带几个字节的指令（解析器必须跳过它们）。
    /// </summary>
    public static TestGlyph Simple(int advance, params (int X, int Y, bool On)[][] contours) => new(advance, EncodeSimple(contours, instructions: [0xB0, 0x00]));

    /// <summary>组合字形。</summary>
    public static TestGlyph Composite(int advance, params TestComponent[] components) => new(advance, EncodeComposite(components));

    /// <summary>一个轴对齐的正方形轮廓（顺时针，字体坐标 y 向上）。</summary>
    public static (int X, int Y, bool On)[] Square(int left, int bottom, int size) =>
        [(left, bottom, true), (left, bottom + size, true), (left + size, bottom + size, true), (left + size, bottom, true)];

    /// <summary>
    /// 编码简单字形。
    /// </summary>
    public static byte[] EncodeSimple((int X, int Y, bool On)[][] contours, byte[] instructions)
    {
        var points = contours.SelectMany(c => c).ToArray();
        var output = new List<byte>();
        WriteInt16(output, contours.Length);
        WriteBoundingBox(output, points.Select(p => (p.X, p.Y)).ToArray());

        var end = -1;
        foreach (var contour in contours)
        {
            end += contour.Length;
            WriteUInt16(output, end);
        }

        WriteUInt16(output, instructions.Length);
        output.AddRange(instructions);

        var flags = new byte[points.Length];
        var xBytes = new List<byte>();
        var yBytes = new List<byte>();
        int previousX = 0, previousY = 0;
        for (var i = 0; i < points.Length; i++)
        {
            var flag = points[i].On ? (byte)0x01 : (byte)0x00;
            flag |= EncodeDelta(points[i].X - previousX, 0x02, 0x10, xBytes);
            flag |= EncodeDelta(points[i].Y - previousY, 0x04, 0x20, yBytes);
            flags[i] = flag;
            previousX = points[i].X;
            previousY = points[i].Y;
        }

        // 相同的连续标志压成「标志 + REPEAT + 次数」
        for (var i = 0; i < flags.Length;)
        {
            var run = 1;
            while (i + run < flags.Length && flags[i + run] == flags[i] && run < 256)
            {
                run++;
            }

            if (run > 1)
            {
                output.Add((byte)(flags[i] | 0x08));
                output.Add((byte)(run - 1));
            }
            else
            {
                output.Add(flags[i]);
            }

            i += run;
        }

        output.AddRange(xBytes);
        output.AddRange(yBytes);
        return [.. output];
    }

    private static byte EncodeDelta(int delta, byte shortFlag, byte sameFlag, List<byte> bytes)
    {
        if (delta == 0)
        {
            return sameFlag;
        }

        if (Math.Abs(delta) <= 255)
        {
            bytes.Add((byte)Math.Abs(delta));
            return delta > 0 ? (byte)(shortFlag | sameFlag) : shortFlag;
        }

        WriteInt16(bytes, delta);
        return 0;
    }

    private static byte[] EncodeComposite(TestComponent[] components)
    {
        var output = new List<byte>();
        WriteInt16(output, -1);
        WriteBoundingBox(output, [(0, 0)]);
        for (var i = 0; i < components.Length; i++)
        {
            var c = components[i];
            var words = c.ForceWords || c.Argument1 is < -128 or > 127 || c.Argument2 is < -128 or > 127 || (!c.XyValues && (c.Argument1 > 255 || c.Argument2 > 255));
            ushort flags = 0;
            flags |= words ? (ushort)0x0001 : (ushort)0;
            flags |= c.XyValues ? (ushort)0x0002 : (ushort)0;
            flags |= c.Scale.HasValue ? (ushort)0x0008 : (ushort)0;
            flags |= i < components.Length - 1 ? (ushort)0x0020 : (ushort)0;
            flags |= c.XyScale.HasValue ? (ushort)0x0040 : (ushort)0;
            flags |= c.TwoByTwo.HasValue ? (ushort)0x0080 : (ushort)0;
            flags |= c.ScaledOffset ? (ushort)0x0800 : (ushort)0;
            flags |= c.UnscaledOffset ? (ushort)0x1000 : (ushort)0;
            WriteUInt16(output, flags);
            WriteUInt16(output, c.Glyph);
            if (words)
            {
                WriteInt16(output, c.Argument1);
                WriteInt16(output, c.Argument2);
            }
            else
            {
                output.Add((byte)c.Argument1);
                output.Add((byte)c.Argument2);
            }

            if (c.Scale is { } s)
            {
                WriteF2Dot14(output, s);
            }
            else if (c.XyScale is { } xy)
            {
                WriteF2Dot14(output, xy.X);
                WriteF2Dot14(output, xy.Y);
            }
            else if (c.TwoByTwo is { } m)
            {
                WriteF2Dot14(output, m.XScale);
                WriteF2Dot14(output, m.Scale01);
                WriteF2Dot14(output, m.Scale10);
                WriteF2Dot14(output, m.YScale);
            }
        }

        return [.. output];
    }

    private static void WriteBoundingBox(List<byte> output, (int X, int Y)[] points)
    {
        WriteInt16(output, points.Min(p => p.X));
        WriteInt16(output, points.Min(p => p.Y));
        WriteInt16(output, points.Max(p => p.X));
        WriteInt16(output, points.Max(p => p.Y));
    }

    private static void WriteF2Dot14(List<byte> output, float value) => WriteInt16(output, (int)MathF.Round(value * 16384f));

    private static void WriteInt16(List<byte> output, int value) => WriteUInt16(output, (ushort)(short)value);

    private static void WriteUInt16(List<byte> output, int value)
    {
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }
}
