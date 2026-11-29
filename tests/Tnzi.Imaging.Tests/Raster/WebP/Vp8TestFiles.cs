using System.Buffers.Binary;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// VP8 解码器测试用的样本读取：从 RIFF / WebP 文件里取出「VP8 」块的内容（简单格式与 VP8X 扩展格式都行），
/// 以及读参考 RGBA 并把 alpha 换成 255。
/// </summary>
/// <remarks>
/// 只是测试替身，不是容器解码器：不校验 VP8X 标志、不处理 ALPH 与动画，只按块头逐块往后找。
/// 但它要经得起模糊测试的变异，所以块长度一律对照剩余长度检查，坏文件只抛解码器允许抛的异常。
/// </remarks>
internal static class Vp8TestFiles
{
    /// <summary>样本目录（相对于测试输出目录）。</summary>
    public const string AssetDirectory = "Raster/WebP/Assets/lossy/";

    private const int RiffHeaderLength = 12;
    private const int ChunkHeaderLength = 8;

    /// <summary>读一个样本文件。</summary>
    public static byte[] ReadFile(string name) => RasterAssert.ReadAsset(AssetDirectory + name + ".webp");

    /// <summary>读一个样本的 VP8 块内容。</summary>
    public static byte[] ReadPayload(string name) => ExtractPayload(ReadFile(name));

    /// <summary>读参考解码器的 RGBA 输出，alpha 一律换成 255（VP8 解出的是不透明图，alpha 归容器管）。</summary>
    public static byte[] ReadOpaqueReference(string name)
    {
        var rgba = RasterAssert.ReadAsset(AssetDirectory + name + ".rgba");
        for (var i = 3; i < rgba.Length; i += 4)
        {
            rgba[i] = 255;
        }

        return rgba;
    }

    /// <summary>文件开头是不是 RIFF / WEBP。</summary>
    public static bool IsWebP(ReadOnlySpan<byte> file) =>
        file.Length >= RiffHeaderLength && file[..4].SequenceEqual("RIFF"u8) && file.Slice(8, 4).SequenceEqual("WEBP"u8);

    /// <summary>
    /// 找到第一个「VP8 」块并返回它的内容。
    /// </summary>
    /// <exception cref="UnknownImageFormatException">不是 WebP 文件。</exception>
    /// <exception cref="InvalidImageContentException">块头越界或没有 VP8 块。</exception>
    public static byte[] ExtractPayload(ReadOnlySpan<byte> file)
    {
        if (!IsWebP(file))
        {
            throw new UnknownImageFormatException("Not a RIFF/WEBP file.");
        }

        long position = RiffHeaderLength;
        while (position + ChunkHeaderLength <= file.Length)
        {
            var at = (int)position;
            var size = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(at + 4, 4));
            if (size > file.Length - position - ChunkHeaderLength)
            {
                throw new InvalidImageContentException("A RIFF chunk runs past the end of the file.");
            }

            if (file.Slice(at, 4).SequenceEqual("VP8 "u8))
            {
                return file.Slice(at + ChunkHeaderLength, (int)size).ToArray();
            }

            position += ChunkHeaderLength + size + (size & 1);
        }

        throw new InvalidImageContentException("The file has no VP8 chunk.");
    }
}
