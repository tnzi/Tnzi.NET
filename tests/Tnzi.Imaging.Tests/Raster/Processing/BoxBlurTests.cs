using System.Diagnostics;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 大 sigma 的盒式近似：盒宽的方差、流式横向与纵向滤波与朴素定义一致、开销与 sigma 无关。
/// </summary>
public class BoxBlurTests
{
    [Theory]
    [InlineData(3f, 0.06)]
    [InlineData(4.5f, 0.05)]
    [InlineData(12f, 0.015)]
    [InlineData(64f, 0.005)]
    public void BoxRadii_ApproximateTheRequestedSigma(float sigma, double tolerance)
    {
        var radii = BoxBlur.BoxRadii(sigma);

        radii.Length.ShouldBe(3);
        var variance = radii.Sum(r => ((((2.0 * r) + 1) * ((2.0 * r) + 1)) - 1) / 12);
        Math.Sqrt(variance).ShouldBe(sigma, sigma * tolerance);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 7)]
    [InlineData(3, 1)]
    [InlineData(50, 0)]
    [InlineData(50, 4)]
    [InlineData(50, 40)]
    [InlineData(50, 200)]
    public void StreamingFilter_MatchesTheClampedBoxDefinition(int length, int radius)
    {
        const int width = 3;
        var random = new Random(length * 1000 + radius);
        var input = Enumerable.Range(0, length)
            .Select(_ => Enumerable.Range(0, width).Select(_ => new Vector4(random.Next(256), random.Next(256), random.Next(256), random.Next(256))).ToArray())
            .ToArray();

        var filter = new StreamingBoxFilter(length, radius, capacity: 8);
        filter.Reset(width);
        var outputs = new Vector4[length][];
        var buffer = new Vector4[width];
        foreach (var row in input)
        {
            filter.Push(row);
            while (filter.TryTake(buffer, out var index))
            {
                outputs[index] = [.. buffer];
            }
        }

        for (var y = 0; y < length; y++)
        {
            outputs[y].ShouldNotBeNull($"row {y} was never produced");
            for (var x = 0; x < width; x++)
            {
                var expected = Vector4.Zero;
                for (var j = y - radius; j <= y + radius; j++)
                {
                    expected += input[Math.Clamp(j, 0, length - 1)][x];
                }

                expected /= (2 * radius) + 1;
                Vector4.Distance(outputs[y][x], expected).ShouldBeLessThan(0.01f, $"row {y}, column {x}");
            }
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 7)]
    [InlineData(3, 1)]
    [InlineData(50, 0)]
    [InlineData(50, 4)]
    [InlineData(50, 40)]
    [InlineData(50, 200)]
    public void StreamingLine_MatchesTheClampedBoxDefinition_ForAnySegmentation(int length, int radius)
    {
        var random = new Random(length * 1000 + radius);
        var input = Enumerable.Range(0, length)
            .Select(_ => new Vector4(random.Next(256), random.Next(256), random.Next(256), random.Next(256)))
            .ToArray();

        // 分段方式只影响内存，不影响结果：一次推完与一个一个推、取的缓冲大小不同，输出逐位相同。
        var whole = RunLine(input, radius, segment: length, takeBuffer: length);
        foreach (var (segment, takeBuffer) in new[] { (1, 1), (2, 5), (7, 3), (length, 1) })
        {
            RunLine(input, radius, segment, takeBuffer).ShouldBe(whole, $"segment {segment}, take buffer {takeBuffer}");
        }

        for (var i = 0; i < length; i++)
        {
            var expected = Vector4.Zero;
            for (var j = i - radius; j <= i + radius; j++)
            {
                expected += input[Math.Clamp(j, 0, length - 1)];
            }

            expected /= (2 * radius) + 1;
            Vector4.Distance(whole[i], expected).ShouldBeLessThan(0.01f, $"position {i}");
        }
    }

    [Fact]
    public void StreamingLine_RejectsAPushBeforeTheOutputsWereTaken()
    {
        var line = new StreamingBoxLine(radius: 1, maxPush: 4);
        line.Reset(100);
        line.Push(new Vector4[4]);
        line.Push(new Vector4[4]);

        // 窗口只留得下 4 + 2r + 2 个输入：不取走输出就继续推，要么覆盖还要用的输入，要么明确地失败。
        Should.Throw<InvalidOperationException>(() => line.Push(new Vector4[4]));
        Should.Throw<InvalidOperationException>(() => line.Push(new Vector4[5]));
    }

    [Fact]
    public void LargeSigma_SpreadsAPointSymmetrically()
    {
        var source = new RasterImage(61, 61, Rgba32.Black);
        source[30, 30] = Rgba32.White;
        source[29, 30] = Rgba32.White;
        source[31, 30] = Rgba32.White;
        source[30, 29] = Rgba32.White;
        source[30, 31] = Rgba32.White;

        var result = RasterProcessing.GaussianBlur(source, 4f);

        result[30, 30].R.ShouldBeGreaterThan(result[34, 30].R);
        result[34, 30].R.ShouldBeGreaterThan(result[40, 30].R);
        result[26, 30].ShouldBe(result[34, 30]);
        result[30, 26].ShouldBe(result[30, 34]);
        result[26, 34].ShouldBe(result[34, 26]);
    }

    [Fact]
    public void Cost_DoesNotGrowWithSigma()
    {
        var source = ProcessingSamples.Pattern(400, 300);
        RasterProcessing.GaussianBlur(source, 4f);

        // 两种 sigma 交替计时、各取最快的一次：负载突发只会拖慢某一轮，不会整组落在其中一边，
        // 满负荷跑全部测试时比「先测完一种再测另一种」稳得多。
        var small = TimeSpan.MaxValue;
        var large = TimeSpan.MaxValue;
        for (var round = 0; round < 7; round++)
        {
            small = Min(small, Time(() => RasterProcessing.GaussianBlur(source, 4f)));
            large = Min(large, Time(() => RasterProcessing.GaussianBlur(source, 64f)));
        }

        // 精确核在 σ = 64 时每像素的乘加次数是 σ = 4 时的 15 倍；盒式近似应当差不多一样快。放宽到 10 倍以容忍噪声。
        large.ShouldBeLessThan((small * 10) + TimeSpan.FromMilliseconds(50));
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static TimeSpan Time(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        return watch.Elapsed;
    }

    /// <summary>把 <paramref name="input"/> 按 <paramref name="segment"/> 个一段推过一遍横向流式滤波，每段推完就取空。</summary>
    private static Vector4[] RunLine(Vector4[] input, int radius, int segment, int takeBuffer)
    {
        var line = new StreamingBoxLine(radius, segment);
        line.Reset(input.Length);
        var output = new List<Vector4>();
        var buffer = new Vector4[takeBuffer];
        for (var start = 0; start < input.Length; start += segment)
        {
            line.Push(input.AsSpan(start, Math.Min(segment, input.Length - start)));
            int taken;
            while ((taken = line.Take(buffer)) > 0)
            {
                output.AddRange(buffer.AsSpan(0, taken));
            }
        }

        output.Count.ShouldBe(input.Length);
        return [.. output];
    }
}
