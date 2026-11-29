namespace Tnzi.Imaging.Tests;

/// <summary>
/// 处理测试共用的样本图：从原始 RGBA 字节建图，以及几种合成图案。
/// </summary>
internal static class ProcessingSamples
{
    /// <summary>参考夹具的输入（48×40，不透明）。</summary>
    public const int FixtureWidth = 48;

    /// <inheritdoc cref="FixtureWidth"/>
    public const int FixtureHeight = 40;

    /// <summary>读 <c>Raster/Processing/Assets/</c> 下的一个原始 RGBA 文件。</summary>
    public static byte[] ReadAsset(string name) => RasterAssert.ReadAsset($"Raster/Processing/Assets/{name}");

    /// <summary>参考夹具的输入图。</summary>
    public static RasterImage FixtureInput() => FromRgba(ReadAsset("input-48x40.rgba"), FixtureWidth, FixtureHeight);

    /// <summary>原始 RGBA 字节 → 图。</summary>
    public static RasterImage FromRgba(byte[] rgba, int width, int height)
    {
        var pixels = new Rgba32[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Rgba32(rgba[i * 4], rgba[(i * 4) + 1], rgba[(i * 4) + 2], rgba[(i * 4) + 3]);
        }

        return new RasterImage(width, height, pixels);
    }

    /// <summary>每个像素颜色都不同的图（便于发现错位、越界取样与入参被改）。</summary>
    public static RasterImage Pattern(int width, int height, byte alpha = 255)
    {
        var image = new RasterImage(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                image[x, y] = new Rgba32((byte)(x * 37), (byte)(y * 59), (byte)((x * 11) + (y * 7)), alpha);
            }
        }

        return image;
    }

    /// <summary>1 像素的黑白棋盘格。</summary>
    public static RasterImage Checkerboard(int width, int height)
    {
        var image = new RasterImage(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                image[x, y] = (x + y) % 2 == 0 ? Rgba32.White : Rgba32.Black;
            }
        }

        return image;
    }
}
