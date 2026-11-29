using System.Buffers.Binary;
using System.Diagnostics;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 字体解析器的变异模糊测试：从一份合法字体出发做确定性的随机变异，加入集合、为每个家族的两种风格建字体、
/// 量文字、生成路径，断言每一份变异都只以 <see cref="FontFormatException"/> 结束（或者成功）。
/// </summary>
/// <remarks>
/// <para>
/// 变异的思路与解码器的模糊测试相同：逐位置截断、随机翻转字节、把随机位置的四个字节换成极端值
/// （专打偏移、长度、计数字段）、删除或插入一段。另加一种针对字体的变异：把某条表记录的偏移或长度换成极端值，
/// 因为表目录是字体里每一个偏移的源头。
/// </para>
/// <para>
/// 越界、溢出、空引用、栈溢出、死循环、按声明数量的巨大分配，都算解析器缺陷。种子固定，失败可复现：
/// 断言信息里带着出问题的那一次迭代与变异后的字节。
/// </para>
/// </remarks>
internal static class FontFuzz
{
    private static readonly uint[] ExtremeWords = [0u, 0xFFFFFFFFu, 0x7FFFFFFFu, 0x80000000u, 0x0000FFFFu, 0xFFFF0000u, 1u, 0x00010000u];

    /// <summary>
    /// 对一份样本跑逐位置截断与 <paramref name="iterations"/> 次随机变异。
    /// </summary>
    /// <param name="sample">合法字体。</param>
    /// <param name="text">每份变异都要画的文字（应覆盖样本里的各种字形）。</param>
    /// <param name="iterations">随机变异次数。</param>
    /// <param name="seed">随机种子。</param>
    /// <returns>成功载入并画完的变异数（用来确认变异没有全部在表目录就被拒掉）。</returns>
    public static int Run(byte[] sample, string text, int iterations, int seed)
    {
        var random = new Random(seed);
        var survived = 0;

        var step = Math.Max(1, sample.Length / 512);
        for (var length = 0; length < sample.Length; length += step)
        {
            survived += Survive(sample.AsSpan(0, length).ToArray(), text, $"truncated to {length} bytes") ? 1 : 0;
        }

        for (var i = 0; i < iterations; i++)
        {
            survived += Survive(Mutate(sample, random), text, $"iteration {i} (seed {seed})") ? 1 : 0;
        }

        return survived;
    }

    /// <summary>
    /// 用一份输入走一遍公开 API：加入集合、两种风格建字体、HasGlyph、MeasureText、四种对齐生成路径。
    /// </summary>
    /// <returns>是否成功走完（false = 以 <see cref="FontFormatException"/> 拒绝）。</returns>
    public static bool Survive(byte[] data, string text, string label)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var collection = new FontCollection();
            foreach (var family in collection.Add(data))
            {
                foreach (var style in new[] { FontStyle.Regular, FontStyle.Bold })
                {
                    var font = family.CreateFont(48f, style);
                    font.HasGlyph('A');
                    font.MeasureText(text);
                    font.CreateTextPath(text, new PointF(10, 10));
                    font.CreateTextPath(text, new PointF(10, 10), HorizontalAlignment.Center, VerticalAlignment.Center);
                    font.CreateTextPath(text, new PointF(10, 10), HorizontalAlignment.Right, VerticalAlignment.Bottom);
                }
            }

            return true;
        }
        catch (FontFormatException)
        {
            return false;
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException(
                $"Font parsing threw {ex.GetType().Name} on {label}: {ex.Message}\nInput (base64, {data.Length} bytes): {Convert.ToBase64String(data)}\n{ex}");
        }
        finally
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(15))
            {
                throw new Xunit.Sdk.XunitException($"Font parsing took {watch.Elapsed.TotalSeconds:F1}s on {label}. Input: {Convert.ToBase64String(data)}");
            }
        }
    }

    private static byte[] Mutate(byte[] sample, Random random)
    {
        var data = (byte[])sample.Clone();
        switch (random.Next(5))
        {
            case 0:
                // 翻转 1-8 个随机字节
                for (var n = random.Next(1, 9); n > 0 && data.Length > 0; n--)
                {
                    data[random.Next(data.Length)] ^= (byte)random.Next(1, 256);
                }

                return data;

            case 1:
                // 随机位置的四个字节换成极端值（字体全是大端，偶尔也写小端）
                if (data.Length >= 4)
                {
                    var at = random.Next(data.Length - 3);
                    var word = ExtremeWords[random.Next(ExtremeWords.Length)];
                    if (random.Next(4) != 0)
                    {
                        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at), word);
                    }
                    else
                    {
                        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), word);
                    }
                }

                return data;

            case 2:
                // 删掉一段
                if (data.Length > 2)
                {
                    var start = random.Next(data.Length - 1);
                    var count = random.Next(1, Math.Min(64, data.Length - start) + 1);
                    return [.. data.AsSpan(0, start), .. data.AsSpan(start + count)];
                }

                return data;

            case 3:
                // 插入一段随机字节
                {
                    var at = random.Next(data.Length + 1);
                    var junk = new byte[random.Next(1, 65)];
                    random.NextBytes(junk);
                    return [.. data.AsSpan(0, at), .. junk, .. data.AsSpan(at)];
                }

            default:
                // 某条表记录的偏移或长度换成极端值，或在 16 位字段上写一个极端的小值
                MutateTableRecord(data, random);
                return data;
        }
    }

    private static void MutateTableRecord(byte[] data, Random random)
    {
        var directory = data.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(data) == 0x74746366 && data.Length >= 16
            ? (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(12)), int.MaxValue)
            : 0;
        if (directory + 12 > data.Length)
        {
            return;
        }

        var tableCount = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(directory + 4));
        if (tableCount == 0)
        {
            return;
        }

        var record = directory + 12 + (16 * random.Next(tableCount));
        var field = record + (random.Next(2) == 0 ? 8 : 12);
        if (field + 4 > data.Length)
        {
            return;
        }

        var current = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(field));
        var replacement = random.Next(3) switch
        {
            0 => ExtremeWords[random.Next(ExtremeWords.Length)],
            1 => current + (uint)random.Next(-64, 65),
            _ => (uint)random.Next(data.Length + 1)
        };
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(field), replacement);
    }
}
