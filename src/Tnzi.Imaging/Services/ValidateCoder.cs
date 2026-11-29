
namespace Tnzi.Imaging.Services;

/// <summary>
/// 验证码生成类（跨平台：字体取自系统已安装的 TrueType 字体）
/// 所有属性使用 init setter，确保单例注册后线程安全（不可变）
/// </summary>
public class ValidateCoder
{
    /// <summary>
    /// 初始化<see cref="ValidateCoder"/>类的新实例
    /// </summary>
    public ValidateCoder()
    {
        FontNames = [
            // Windows
            "Arial", "Times New Roman", "Courier New", "Verdana", "Georgia",
            // Linux (liberation / dejavu / noto)
            "Liberation Sans", "Liberation Serif", "DejaVu Sans", "Noto Sans"
        ];
        FontNamesForHanzi = [
            // Windows
            "SimSun", "SimHei", "KaiTi", "FangSong", "Microsoft YaHei",
            // Linux（Noto Sans CJK 是 CFF 轮廓，本包的字体引擎只画 TrueType 轮廓，列着是为了装了 TrueType 版本的机器）
            "Noto Sans CJK SC", "WenQuanYi Micro Hei", "WenQuanYi Zen Hei", "Droid Sans Fallback"
        ];
        FontSize = 20;
        FontWidth = FontSize;
        BgColor = new Rgba32(240, 240, 240);
        RandomPointPercent = 0;
        RandomLineCount = 0;
    }

    #region 属性

    /// <summary>
    /// 获取或设置 字体名称集合
    /// </summary>
    public IReadOnlyList<string> FontNames { get; init; }

    /// <summary>
    /// 获取或设置 汉字字体名称集合
    /// </summary>
    public IReadOnlyList<string> FontNamesForHanzi { get; init; }

    /// <summary>
    /// 获取或设置 字体大小
    /// </summary>
    public int FontSize { get; init; }

    /// <summary>
    /// 获取或设置 字体宽度
    /// </summary>
    public int FontWidth { get; init; }

    /// <summary>
    /// 获取或设置 图片高度
    /// </summary>
    public int Height { get; init; }

    /// <summary>
    /// 获取或设置 背景颜色
    /// </summary>
    public Rgba32 BgColor { get; init; }

    /// <summary>
    /// 获取或设置 是否有边框
    /// </summary>
    public bool HasBorder { get; init; }

    /// <summary>
    /// 获取或设置 是否随机位置
    /// </summary>
    public bool RandomPosition { get; init; }

    /// <summary>
    /// 获取或设置 是否随机字体颜色
    /// </summary>
    public bool RandomColor { get; init; }

    /// <summary>
    /// 获取或设置 是否随机倾斜字体
    /// </summary>
    public bool RandomItalic { get; init; }

    /// <summary>
    /// 获取或设置 随机干扰点百分比（百分数形式）
    /// </summary>
    public double RandomPointPercent { get; init; }

    /// <summary>
    /// 获取或设置 随机干扰线数量
    /// </summary>
    public int RandomLineCount { get; init; }

    #endregion

    #region 公共方法

    /// <summary>
    /// 获取指定长度的验证码字符串
    /// </summary>
    /// <param name="length">验证码长度</param>
    /// <param name="codeType">验证码类型</param>
    /// <returns>验证码字符串</returns>
    public string GetCode(int length, ValidateCodeType codeType = ValidateCodeType.NumberAndLetter)
    {
        Check.GreaterThan(length, 0);

        return codeType switch
        {
            ValidateCodeType.Number => GetRandomNums(length),
            ValidateCodeType.Hanzi => GetRandomHanzis(length),
            _ => GetRandomNumsAndLetters(length)
        };
    }

    /// <summary>
    /// 获取指定字符串的验证码图片（返回字节数组）
    /// </summary>
    /// <param name="code">验证码字符串</param>
    /// <param name="codeType">验证码类型</param>
    /// <returns>验证码图片的字节数组（PNG格式）</returns>
    public byte[] CreateImageBytes(string code, ValidateCodeType codeType)
    {
        Check.NotNullOrEmpty(code);

        return ImageCodec.EncodePng(CreateImageInternal(code, codeType));
    }

    /// <summary>
    /// 获取指定字符串的验证码图片（返回Image对象）
    /// </summary>
    /// <param name="code">验证码字符串</param>
    /// <param name="codeType">验证码类型</param>
    /// <returns>验证码图片</returns>
    public RasterImage CreateImage(string code, ValidateCodeType codeType)
    {
        Check.NotNullOrEmpty(code);

        return CreateImageInternal(code, codeType);
    }

    /// <summary>
    /// 获取指定长度的验证码图片
    /// </summary>
    /// <param name="length">验证码长度</param>
    /// <param name="code">输出的验证码字符串</param>
    /// <param name="codeType">验证码类型</param>
    /// <returns>验证码图片的字节数组（PNG格式）</returns>
    public byte[] CreateImageBytes(int length, out string code, ValidateCodeType codeType = ValidateCodeType.NumberAndLetter)
    {
        Check.GreaterThan(length, 0);

        code = GetCode(length, codeType);
        return CreateImageBytes(code, codeType);
    }

    /// <summary>
    /// 获取指定长度的验证码图片
    /// </summary>
    /// <param name="length">验证码长度</param>
    /// <param name="code">输出的验证码字符串</param>
    /// <param name="codeType">验证码类型</param>
    /// <returns>验证码图片</returns>
    public RasterImage CreateImage(int length, out string code, ValidateCodeType codeType = ValidateCodeType.NumberAndLetter)
    {
        Check.GreaterThan(length, 0);

        code = GetCode(length, codeType);
        return CreateImage(code, codeType);
    }

    #endregion

    #region 私有方法

    private RasterImage CreateImageInternal(string code, ValidateCodeType codeType)
    {
        int width = FontWidth * code.Length + FontWidth;
        int height = Height > 0 ? Height : FontSize + FontSize / 2;

        var image = new RasterImage(width, height, BgColor);
        var canvas = new RasterCanvas(image);

        // 绘制边框
        if (HasBorder)
        {
            var border = new PathBuilder().AddRectangle(new RectangleF(0, 0, width - 1, height - 1)).Build();
            canvas.StrokePath(Rgba32.Silver, 1, border);
        }

        // 绘制干扰线
        for (int i = 0; i < RandomLineCount; i++)
        {
            var start = new PointF(Random.Shared.Next(width), Random.Shared.Next(height));
            var end = new PointF(Random.Shared.Next(width), Random.Shared.Next(height));

            Rgba32 lineColor = RandomColor
                ? new Rgba32((byte)Random.Shared.Next(70, 200), (byte)Random.Shared.Next(70, 200), (byte)Random.Shared.Next(70, 200))
                : new Rgba32(90, 90, 90);

            canvas.DrawLine(lineColor, 2, start, end);
        }

        // 绘制干扰点
        int pointCount = (int)(width * height * RandomPointPercent / 100);
        for (int i = 0; i < pointCount; i++)
        {
            int x = Random.Shared.Next(width);
            int y = Random.Shared.Next(height);
            Rgba32 pointColor = RandomColor
                ? new Rgba32((byte)Random.Shared.Next(100, 200), (byte)Random.Shared.Next(100, 200), (byte)Random.Shared.Next(100, 200))
                : new Rgba32(100, 100, 100);

            canvas.FillRectangle(pointColor, new RectangleF(x, y, 2, 2));
        }

        // 绘制验证码字符
        // 汉字验证码走 FontNamesForHanzi，其余走 FontNames；挑的是第一个能画出全部字符的字体
        // （拉丁字体多数不含汉字，用它就是一排方框，而它并不报错）。
        var preferredFonts = codeType == ValidateCodeType.Hanzi ? FontNamesForHanzi : FontNames;
        var font = FontResolver.Resolve(preferredFonts, code).CreateFont(FontSize, FontStyle.Bold);

        // 每个字符水平占一个 FontWidth 槽位；垂直方向以图片中线为基准居中对齐
        // （字形顶部钉在 y = FontSize 的写法会让 24px 粗体字画到 y≈48、超出 36px 图片高度而被底部裁切）。
        // 随机位置模式在中线附近做有界抖动，仍保证不越界。
        float centerY = height / 2f;
        int jitter = Math.Max(1, FontSize / 6);
        var defaultCharColor = new Rgba32((byte)(255 - BgColor.R), (byte)(255 - BgColor.G), (byte)(255 - BgColor.B));

        for (int i = 0; i < code.Length; i++)
        {
            float slotCenterX = i * FontWidth + FontWidth / 2f + FontWidth / 2f; // 槽位中心（含左侧半格留白）
            float x = RandomPosition ? slotCenterX + Random.Shared.Next(-FontWidth / 4, FontWidth / 4 + 1) : slotCenterX;
            float y = RandomPosition ? centerY + Random.Shared.Next(-jitter, jitter + 1) : centerY;

            Rgba32 charColor = RandomColor
                ? new Rgba32((byte)Random.Shared.Next(50, 150), (byte)Random.Shared.Next(50, 150), (byte)Random.Shared.Next(50, 150))
                : defaultCharColor;

            var glyph = font.CreateTextPath(code[i].ToString(), new PointF(x, y), HorizontalAlignment.Center, VerticalAlignment.Center);

            if (RandomItalic)
            {
                // 以字符中心为原点水平错切：只倾斜这个字，不把它推出自己的槽位。
                var skew = Matrix3x2.CreateTranslation(-x, -y)
                           * Matrix3x2.CreateSkew((float)(Random.Shared.Next(2, 9) / 10.0 - 0.5), 0.001f)
                           * Matrix3x2.CreateTranslation(x, y);
                glyph = glyph.Transform(skew);
            }

            // 填充之外再描一圈 1px 的边：笔画更粗，扫描识别更难，人眼更易读。
            canvas.FillPath(charColor, glyph);
            canvas.StrokePath(charColor, 1, glyph);
        }

        return image;
    }

    private static string GetRandomNums(int length)
    {
        var result = new char[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = (char)('0' + Random.Shared.Next(0, 10));
        }
        return new string(result);
    }

    // 缓存可用字符数组，避免每次调用都 Split
    private static readonly string[] AllChars = "2,3,4,5,6,7,8,9,A,B,C,D,E,F,G,H,J,K,M,N,P,Q,R,S,T,U,V,W,X,Y,Z,a,b,c,d,e,f,g,h,k,m,n,p,q,r,s,t,u,v,w,x,y,z".Split(',');

    private static string GetRandomNumsAndLetters(int length)
    {
        // 允许重复字符，避免 length > 可用字符数时死循环
        var result = new char[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = AllChars[Random.Shared.Next(AllChars.Length)][0];
        }
        return new string(result);
    }

    /// <summary>
    /// 获取汉字验证码
    /// </summary>
    /// <param name="length">验证码长度</param>
    /// <returns>汉字验证码字符串</returns>
    private static string GetRandomHanzis(int length)
    {
        // 常用汉字Unicode范围：\u4e00-\u9fa5
        var result = new StringBuilder();
        for (int i = 0; i < length; i++)
        {
            int unicode = Random.Shared.Next(0x4e00, 0x9fa5);
            result.Append((char)unicode);
        }
        return result.ToString();
    }

    #endregion
}
