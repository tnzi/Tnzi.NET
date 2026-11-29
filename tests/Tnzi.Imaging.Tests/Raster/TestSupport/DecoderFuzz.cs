using System.Buffers.Binary;
using System.Diagnostics;
using Tnzi.Imaging.Raster.Codecs;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 解码器的变异模糊测试：从一份合法样本出发做确定性的随机变异，断言解码器对每一份变异都只以允许的方式结束。
/// </summary>
/// <remarks>
/// <para>
/// 「允许的方式」只有三种：解出一张图、抛 <see cref="ImageFormatException"/> 的子类、抛像素上限异常。
/// 越界、溢出、空引用、无限循环、按文件声明的长度无上限地分配内存，都算解码器缺陷：
/// 这正是 2026 年那批 ImageSharp 公告的形状（解压器越界写、条目数让解析空转、按未校验的维度预分配）。
/// </para>
/// <para>
/// 直接调用解码器本身，而不是经 <see cref="ImageCodec"/>：后者会把漏出来的运行时异常兜成「内容损坏」，
/// 那是生产环境的第二道防线，不能让它替解码器的缺陷打掩护。
/// </para>
/// <para>
/// 变异种类：在每个位置截断（短样本逐字节、长样本按步长）、随机翻转若干字节、把随机位置的四个字节换成
/// 极端值（0、0xFF、0x7FFFFFFF、0x80000000 一类，专打长度与计数字段）、随机删除或插入一段。
/// 种子固定，失败可复现：断言信息里带着出问题的那一次迭代与变异后的字节。
/// </para>
/// </remarks>
internal static class DecoderFuzz
{
    /// <summary>解码时的像素上限：足够解出样本，又让「声明一个巨大尺寸」的变异在分配之前就被拦下。</summary>
    private const long FuzzMaxPixels = 4_000_000;

    private static readonly uint[] ExtremeWords = [0u, 0xFFFFFFFFu, 0x7FFFFFFFu, 0x80000000u, 0x0000FFFFu, 0xFFFF0000u, 1u, 0x00010000u];

    /// <summary>
    /// 对一份样本跑 <paramref name="iterations"/> 次随机变异，外加逐位置截断。
    /// </summary>
    /// <param name="decoder">被测解码器。</param>
    /// <param name="sample">合法样本。</param>
    /// <param name="iterations">随机变异次数。</param>
    /// <param name="seed">随机种子。</param>
    /// <param name="perCaseTimeout">单次解码的时间上限（检测死循环与灾难性的回溯）；默认 15 秒，正常样本几毫秒就结束，余量留给满负荷的 CI。</param>
    public static void Run(IImageDecoder decoder, byte[] sample, int iterations, int seed, TimeSpan? perCaseTimeout = null)
    {
        var timeout = perCaseTimeout ?? TimeSpan.FromSeconds(15);
        var options = new ImageDecodeOptions { MaxPixels = FuzzMaxPixels };
        var random = new Random(seed);

        var step = Math.Max(1, sample.Length / 512);
        for (var length = 0; length < sample.Length; length += step)
        {
            Survive(decoder, sample.AsSpan(0, length).ToArray(), options, timeout, $"truncated to {length} bytes");
        }

        for (var i = 0; i < iterations; i++)
        {
            var mutated = Mutate(sample, random);
            Survive(decoder, mutated, options, timeout, $"iteration {i} (seed {seed})");
        }
    }

    /// <summary>
    /// 解码一份输入，断言它只以允许的方式结束、且没有超时。
    /// </summary>
    public static void Survive(IImageDecoder decoder, byte[] data, ImageDecodeOptions options, TimeSpan timeout, string label)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            decoder.Identify(data, options);
        }
        catch (Exception ex) when (IsAllowed(ex))
        {
        }
        catch (Exception ex)
        {
            throw Failure("Identify", ex, data, label);
        }

        try
        {
            decoder.Decode(data, options, CancellationToken.None);
        }
        catch (Exception ex) when (IsAllowed(ex))
        {
        }
        catch (Exception ex)
        {
            throw Failure("Decode", ex, data, label);
        }

        if (watch.Elapsed > timeout)
        {
            throw new Xunit.Sdk.XunitException(
                $"{decoder.Format.FormatName} took {watch.Elapsed.TotalSeconds:F1}s on {label} (limit {timeout.TotalSeconds:F0}s). Input: {Convert.ToBase64String(data)}");
        }
    }

    private static bool IsAllowed(Exception ex) => ex is ImageFormatException or ImageDecodeLimitExceededException;

    private static Xunit.Sdk.XunitException Failure(string stage, Exception ex, byte[] data, string label) =>
        new($"{stage} threw {ex.GetType().Name} on {label}: {ex.Message}\nInput (base64, {data.Length} bytes): {Convert.ToBase64String(data)}\n{ex}");

    private static byte[] Mutate(byte[] sample, Random random)
    {
        var data = (byte[])sample.Clone();
        var kind = random.Next(4);

        switch (kind)
        {
            case 0:
                // 翻转 1-8 个随机字节
                for (var n = random.Next(1, 9); n > 0 && data.Length > 0; n--)
                {
                    data[random.Next(data.Length)] ^= (byte)random.Next(1, 256);
                }

                return data;

            case 1:
                // 把一个随机位置的四个字节换成极端值（打长度、计数、尺寸字段），大小端都试
                if (data.Length >= 4)
                {
                    var at = random.Next(data.Length - 3);
                    var word = ExtremeWords[random.Next(ExtremeWords.Length)];
                    if (random.Next(2) == 0)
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

            default:
                // 插入一段随机字节
                {
                    var at = random.Next(data.Length + 1);
                    var junk = new byte[random.Next(1, 65)];
                    random.NextBytes(junk);
                    return [.. data.AsSpan(0, at), .. junk, .. data.AsSpan(at)];
                }
        }
    }
}
