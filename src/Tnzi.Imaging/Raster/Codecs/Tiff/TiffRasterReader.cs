namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 按布局把第一页的全部条带 / 分块解压、拆样本、换算颜色，拼成一张 <see cref="RasterImage"/>。
/// </summary>
/// <remarks>
/// <para>
/// 调用前布局已经通过 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>。这里分配的东西都由已校验的值决定：
/// 输出像素（宽 × 高）、每个平面一块解压缓冲区（<see cref="TiffImageLayout.SegmentBytes"/>）、
/// 一行样本（条带 / 分块宽 × 每像素样本数）。
/// </para>
/// <para>
/// 分块图的边缘分块照常按完整分块解压（文件里存的就是完整分块），只把落在图像之内的部分拷出来。
/// 分平面存储时，同一位置的各个平面一起解压，再按像素合并。
/// </para>
/// </remarks>
internal static class TiffRasterReader
{
    /// <summary>
    /// 解码。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="layout">已校验、已通过像素上限的布局。</param>
    /// <param name="cancellationToken">取消令牌：每个条带 / 分块、每一行检查一次。</param>
    public static RasterImage Read(ReadOnlySpan<byte> data, TiffImageLayout layout, CancellationToken cancellationToken)
    {
        layout.EnsureWorkingMemoryWithinBudget();

        var width = layout.Width;
        var height = layout.Height;
        var rowBytes = (int)layout.SegmentRowBytes;
        var pixels = new Rgba32[(long)width * height];

        var planes = new byte[layout.Planes][];
        for (var p = 0; p < planes.Length; p++)
        {
            planes[p] = new byte[layout.SegmentBytes];
        }

        var samples = new ushort[(long)layout.SegmentWidth * layout.SamplesPerPixel];
        var segmentDecoder = new TiffSegmentDecoder(layout, rowBytes);
        var converter = new TiffColorConverter(layout, data);
        var samplesPerRow = layout.SegmentWidth * layout.SamplesPerBufferPixel;

        for (var segment = 0; segment < layout.SegmentsPerPlane; segment++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var x0 = segment % layout.SegmentsAcross * layout.SegmentWidth;
            var y0 = segment / layout.SegmentsAcross * layout.SegmentHeight;
            var columns = Math.Min(layout.SegmentWidth, width - x0);
            var visibleRows = Math.Min(layout.SegmentHeight, height - y0);

            // 条带的最后一个只有剩下那么多行；分块总是完整的 TileLength 行。
            var decodedRows = layout.IsTiled ? layout.SegmentHeight : visibleRows;

            for (var p = 0; p < planes.Length; p++)
            {
                var (offset, length) = layout.GetSegmentRange(data, (p * layout.SegmentsPerPlane) + segment);
                var buffer = planes[p].AsSpan(0, decodedRows * rowBytes);
                segmentDecoder.Decode(data.Slice(offset, length), buffer, decodedRows, cancellationToken);
            }

            for (var r = 0; r < visibleRows; r++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var rowStart = r * rowBytes;
                var target = pixels.AsSpan(((y0 + r) * width) + x0, columns);
                if (converter.SupportsPackedRows)
                {
                    converter.ConvertPacked(planes[0].AsSpan(rowStart, rowBytes), target);
                    continue;
                }

                if (planes.Length == 1)
                {
                    var row = planes[0].AsSpan(rowStart, rowBytes);
                    TiffSampleUnpacker.Unpack(row, layout.BitsPerSample, layout.ByteOrder, Math.Min(samplesPerRow, columns * layout.SamplesPerPixel), samples, 0, 1);
                }
                else
                {
                    for (var p = 0; p < planes.Length; p++)
                    {
                        var row = planes[p].AsSpan(rowStart, rowBytes);
                        TiffSampleUnpacker.Unpack(row, layout.BitsPerSample, layout.ByteOrder, columns, samples, p, layout.SamplesPerPixel);
                    }
                }

                converter.Convert(samples.AsSpan(0, columns * layout.SamplesPerPixel), target);
            }
        }

        return new RasterImage(width, height, pixels);
    }
}
