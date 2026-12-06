// ZXing 的命名空间刻意只在文件级导入：它有自己的 BitMatrix / Dimension / Result 等
// 通用名，全局导入会在整个程序集里和编码库的同名类型互相遮蔽。
using ZXing;

namespace Tnzi.Imaging.Services;

/// <inheritdoc cref="IQrCodeReader"/>
/// <remarks>
/// <para>
/// 基于 ZXing.Net（Apache-2.0，纯托管、零传递依赖）+ 本包的解码器解图。
/// </para>
/// <para>
/// ★★★ <b>绝不能让 <see cref="DecodeHintType.PURE_BARCODE"/> 这个键出现在 <c>Options.Hints</c> 里。</b>
/// ZXing 读这个字典用的是 <c>ContainsKey</c>，<b>从不看值</b> ——
/// 于是 <c>Hints[PURE_BARCODE] = false</c> 会把纯码模式<b>打开</b>。那个模式假设码是完美对齐、
/// 未旋转、没有外边距的，两度歪斜就从「基本都能读」变成「永远读不出来」，而且不报错。
/// <para>
/// 注意<b>不是</b>「设了 <c>Options.PureBarcode = false</c> 就中招」：0.16.11 的这个属性
/// 在赋 <c>false</c> 时会把键<b>删掉</b>。危险的是绕过属性直接写字典。
/// 所以要守的不变量是「这个键不在里面」，而不是「这个属性是 false」——
/// <c>PureBarcodeHint_IsNeverSet</c> 断言的正是前者，
/// <c>PureBarcodeHintWithAFalseValue_BreaksSkewedCodes</c> 则把陷阱本身钉成可执行的事实。
/// </para>
/// </para>
/// <para>
/// <b>重试阶梯只有两级，而且是量出来的</b>（384 组模拟纸质回路：歪斜 0-3.5°、高斯模糊 0-3、
/// 光照渐变、每模块 1.8-4 像素）：<c>HybridBinarizer</c> 一趟捞回 363 组，
/// 最近邻放大 3 倍后再来一趟又捞回 6 组，<c>GlobalHistogramBinarizer</c> <b>一组都没多捞</b>
/// —— 所以它不在阶梯里。加一级从不触发的兜底，日后没有人能判断它还该不该在。
/// </para>
/// <para>
/// 旋转（含倒置）与黑白反相不需要单独的一级：解码器的 <c>AutoRotate</c> 与
/// <c>Options.TryInverted</c> 已经覆盖，靠的是 <see cref="BitmapLuminanceSource"/> 派生出的
/// 旋转与反相视图。
/// </para>
/// </remarks>
public class QrCodeReader : IQrCodeReader
{
    /// <summary>第二级重试的放大倍数。</summary>
    /// <remarks>
    /// 最近邻，不是插值：插值会把模块边缘抹圆，而这一级要救的恰恰是「边缘落在哪个像素上」。
    /// </remarks>
    private const int UpscaleFactor = 3;

    /// <summary>
    /// 放大后允许的最大像素数，超过就跳过第二级。
    /// </summary>
    /// <remarks>
    /// 没有上界的话，一张 600dpi 的整页扫描件放大三倍会变成上亿像素，
    /// 解一次要几十秒 —— 而这一级本来就只在第一级失败后才跑，为它赔上一个请求线程不划算。
    /// </remarks>
    private const long MaxUpscaledPixels = 40_000_000L;

    /// <summary>输入图片任一边的最大像素数。</summary>
    /// <remarks>
    /// 读码的输入是一页扫描件或照片（600 dpi 的 A3 长边约 9900 像素），任一边超过它的输入不值得付解码的代价。
    /// </remarks>
    private const int MaxDimension = 10_000;

    /// <summary>
    /// 读码自己的像素上限：600 dpi 的 A3 整页（7016 × 9933，约 6970 万像素）放得下。
    /// </summary>
    /// <remarks>
    /// 模块的解码上限（<see cref="ImageDecodeGuard.MaxDecodePixels"/>，默认 4000 万）是给缩略图、编辑这类用途的，
    /// 套到读码上会让 600 dpi 的 Legal、A3 扫描页读不了，而纸质回路回来的正是这种页面。
    /// 所以这里取两者中较大的那个；模块上限设为 0（不限）时同样不限，边长上限照样生效。
    /// </remarks>
    private const long MaxScanPixels = 72_000_000L;

    /// <inheritdoc />
    /// <remarks>
    /// <para>解码与读码都是纯计算，在调用线程上同步完成；参数错误同步抛出，其余失败经返回的任务交出。</para>
    /// <para>
    /// 失败的口径与本包其余解码入口（<see cref="ImageDecodeGuard"/>、<see cref="IImageEditor"/>）相同：输入是外来的，
    /// 读不了的图是一次被拒绝的请求（400），不是调用方的编程错误。只有 <c>null</c> 或空数组才是 <see cref="ArgumentException"/>。
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="image"/> 为 <c>null</c> 或空数组。</exception>
    /// <exception cref="ImageFormatException">不是受支持格式的图片，或内容损坏（400）。</exception>
    /// <exception cref="ImageDecodeLimitExceededException">任一边超过 10000 像素，或像素数超过读码的上限（400）。</exception>
    public Task<QrCodeScanResult> ReadAsync(byte[] image, CancellationToken ct = default)
    {
        Check.NotNullOrEmpty(image);

        try
        {
            return Task.FromResult(Read(image, ct));
        }
        catch (Exception ex)
        {
            return Task.FromException<QrCodeScanResult>(ex);
        }
    }

    private static QrCodeScanResult Read(byte[] image, CancellationToken ct)
    {
        var luminance = LoadLuminance(image, ct);

        var payload = DecodeSinglePass(luminance);
        if (payload is not null)
        {
            return new QrCodeScanResult(payload);
        }

        ct.ThrowIfCancellationRequested();

        var upscaledPixels = (long)luminance.Width * luminance.Height * UpscaleFactor * UpscaleFactor;
        if (upscaledPixels > MaxUpscaledPixels)
        {
            return QrCodeScanResult.NotFound;
        }

        return new QrCodeScanResult(DecodeSinglePass(luminance.Upscale(UpscaleFactor, ct)));
    }

    /// <summary>
    /// 解码并只留下亮度平面。
    /// </summary>
    /// <remarks>
    /// 解码出的 RGBA 图（每像素 4 字节）只活到亮度取完：它只在这个方法里被引用，返回后即可回收，
    /// 读码与放大那一级只持有每像素 1 字节的亮度。读码允许的最大输入（7200 万像素）上，
    /// 取亮度那一刻 RGBA 与亮度并存约 360 MB，之后降到亮度的约 72 MB。
    /// </remarks>
    private static BitmapLuminanceSource LoadLuminance(byte[] image, CancellationToken ct)
        => BitmapLuminanceSource.FromImage(Load(image, ct));

    /// <summary>
    /// 按本实现的口径建一个解码器。
    /// </summary>
    /// <remarks>
    /// 测试要能看到这份配置本身（尤其是「PURE_BARCODE 这个键不在里面」），
    /// 所以配置收在这一个方法里，而不是散在调用点上。
    /// </remarks>
    internal static BarcodeReaderGeneric CreateReader()
    {
        var reader = new BarcodeReaderGeneric
        {
            // 90/180/270 度的整体旋转由它覆盖；几度的歪斜由 QR 自身的定位图形覆盖。
            AutoRotate = true
        };

        reader.Options.PossibleFormats = [BarcodeFormat.QR_CODE];
        reader.Options.TryHarder = true;

        // 白底黑码与黑底白码都可能出现（反相扫描、深色底纹上的码）。
        reader.Options.TryInverted = true;

        return reader;
    }

    /// <summary>只跑一趟解码，不做任何重试。</summary>
    /// <remarks>
    /// ★ 对测试开放，是为了让「放大这一级确实在救东西」这条断言写得出来：
    /// 一个从不触发的兜底级和没有这一级是一回事，而只断言「整体读得出来」区分不了两者。
    /// </remarks>
    internal static string? DecodeSinglePass(LuminanceSource source) => CreateReader().Decode(source)?.Text;

    /// <summary>
    /// 解码（第一帧），先按文件头判尺寸。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ <b>先读文件头再解码。</b>本接口的输入是外来的（对方扫描或拍照回传的），
    /// 而尺寸写在文件头里、与文件大小无关：一张几百字节的 PNG 可以声称自己
    /// 60000×60000，解出来就是几个 GB。<see cref="ImageCodec.Identify"/> 只读头不解像素，
    /// 判完边长再解码；解码本身还受 <see cref="MaxScanPixels"/> 与模块上限中较大者的约束。
    /// </para>
    /// <para>
    /// ★ <b>只解首帧。</b>多帧 GIF / 多页 TIFF 的每一帧都是一整张画布，全部解出来时帧数就是一个没有上限的乘数；
    /// 本包的解码器只取第一帧（页）。传真回来的多页 TIFF 读的是第一页。
    /// </para>
    /// </remarks>
    private static RasterImage Load(byte[] image, CancellationToken ct)
    {
        var moduleLimit = ImageDecodeGuard.MaxDecodePixels;
        var options = ImageDecodeGuard.CreateOptions(moduleLimit > 0 ? Math.Max(moduleLimit, MaxScanPixels) : 0);
        var info = ImageCodec.Identify(image, options);
        if (info.Width > MaxDimension || info.Height > MaxDimension)
        {
            throw new ImageDecodeLimitExceededException(
                info.Width,
                info.Height,
                $"The image is {info.Width}x{info.Height}; neither side may exceed {MaxDimension} pixels when reading a code from it.");
        }

        return ImageCodec.Decode(image, options, ct);
    }
}
