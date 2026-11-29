namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 从 glyf 表读出字形轮廓：简单字形直接解码，组合字形递归展开各分量并施加它们的变换
/// （OpenType 规范「glyf - Glyph Data」）。
/// </summary>
/// <remarks>
/// <para>每个字形的数据先由 <see cref="GlyphLocations"/> 限定在它自己的区间里；解析只在这个区间内读。</para>
/// <para>
/// 防护：简单字形的轮廓终点必须严格递增、点数（含之前展开的分量）不超过 <see cref="FontLimits.MaxGlyphPoints"/>，
/// 而且这个上限在分配点数组之前检查；标志的重复计数不得越过点数；组合字形的嵌套深度不超过
/// <see cref="FontLimits.MaxCompositeDepth"/>（引用自身或互相引用的组合字形在这里结束），
/// 展开的分量总数不超过 <see cref="FontLimits.MaxComponentsPerGlyph"/>（挡住扇出放大）；
/// 每个点（简单字形累加之后、分量变换之后）都在 int16 坐标范围内（挡住层层放大的坐标炸弹）；
/// 按点对齐的分量，两个点号都必须指向已有的点。
/// </para>
/// <para>线程安全：只读共享的字体数据，每次调用的中间状态都在调用自己的局部变量里。</para>
/// </remarks>
internal sealed class GlyphOutlineReader
{
    /// <summary>字形头：numberOfContours、xMin、yMin、xMax、yMax。</summary>
    private const int GlyphHeaderSize = 10;

    // 简单字形的点标志（规范「Simple Glyph Flags」）
    private const byte OnCurvePoint = 0x01;
    private const byte XShortVector = 0x02;
    private const byte YShortVector = 0x04;
    private const byte RepeatFlag = 0x08;
    private const byte XIsSameOrPositive = 0x10;
    private const byte YIsSameOrPositive = 0x20;

    // 组合字形的分量标志（规范「Composite Glyph Flags」）
    private const ushort ArgsAreWords = 0x0001;
    private const ushort ArgsAreXyValues = 0x0002;
    private const ushort HasScale = 0x0008;
    private const ushort MoreComponents = 0x0020;
    private const ushort HasXyScale = 0x0040;
    private const ushort HasTwoByTwo = 0x0080;
    private const ushort ScaledComponentOffset = 0x0800;
    private const ushort UnscaledComponentOffset = 0x1000;

    private readonly FontTableReader _glyf;
    private readonly GlyphLocations _locations;

    /// <summary>
    /// 新建读取器。
    /// </summary>
    /// <param name="glyf">glyf 表。</param>
    /// <param name="locations">已验证的 loca 表。</param>
    public GlyphOutlineReader(FontTableReader glyf, GlyphLocations locations)
    {
        _glyf = glyf;
        _locations = Check.NotNull(locations);
    }

    /// <summary>
    /// 读一个字形的轮廓。
    /// </summary>
    /// <param name="glyph">字形编号，0 到 <see cref="GlyphLocations.GlyphCount"/> - 1。</param>
    /// <exception cref="FontFormatException">字形数据损坏，或超过点数、嵌套深度、分量数的上限。</exception>
    public GlyphOutline Read(int glyph)
    {
        var points = new List<GlyphPoint>();
        var contourEnds = new List<int>();
        var components = 0;
        Append(glyph, 0, points, contourEnds, ref components);

        return points.Count == 0 ? GlyphOutline.Empty : new GlyphOutline([.. points], [.. contourEnds]);
    }

    private void Append(int glyph, int depth, List<GlyphPoint> points, List<int> contourEnds, ref int components)
    {
        if (glyph < 0 || glyph >= _locations.GlyphCount)
        {
            throw new FontFormatException($"A composite glyph refers to glyph {glyph}, but the font has {_locations.GlyphCount} glyphs.");
        }

        _locations.GetRange(glyph, out var offset, out var length);
        if (length == 0)
        {
            return;
        }

        if (length < GlyphHeaderSize)
        {
            throw new FontFormatException($"Glyph {glyph} has {length} bytes of data, less than its {GlyphHeaderSize}-byte header.");
        }

        var data = _glyf.Slice(offset, length, "glyf");
        var contourCount = data.ReadInt16(0);
        if (contourCount > 0)
        {
            AppendSimple(glyph, data, contourCount, points, contourEnds);
        }
        else if (contourCount < 0)
        {
            AppendComposite(glyph, data, depth, points, contourEnds, ref components);
        }
    }

    private static void AppendSimple(int glyph, FontTableReader data, int contourCount, List<GlyphPoint> points, List<int> contourEnds)
    {
        var endPoints = (long)GlyphHeaderSize;

        // 先只读最后一条轮廓的终点得到点数，与上限比较，之后才分配：一个声明了几万个点的字形不会先换来一次大分配。
        var pointCount = data.ReadUInt16(endPoints + (2L * (contourCount - 1))) + 1;
        if (points.Count + pointCount > FontLimits.MaxGlyphPoints)
        {
            throw new FontFormatException($"Glyph {glyph} has more than {FontLimits.MaxGlyphPoints} points.");
        }

        var baseIndex = points.Count;
        var previousEnd = -1;
        for (var i = 0; i < contourCount; i++)
        {
            int end = data.ReadUInt16(endPoints + (2L * i));
            if (end <= previousEnd)
            {
                throw new FontFormatException($"Glyph {glyph}: contour end points are not increasing ({end} after {previousEnd}).");
            }

            previousEnd = end;
        }

        var position = endPoints + (2L * contourCount);
        var instructionLength = data.ReadUInt16(position);
        position += 2 + instructionLength;

        var flags = new byte[pointCount];
        for (var i = 0; i < pointCount; i++)
        {
            var flag = data.ReadUInt8(position++);
            flags[i] = flag;
            if ((flag & RepeatFlag) == 0)
            {
                continue;
            }

            // 重复计数不能把标志写到点数之外。
            var repeat = data.ReadUInt8(position++);
            if (repeat > pointCount - 1 - i)
            {
                throw new FontFormatException($"Glyph {glyph}: a flag repeats past the last point.");
            }

            flags.AsSpan(i + 1, repeat).Fill(flag);
            i += repeat;
        }

        var xs = new int[pointCount];
        position = ReadCoordinates(data, position, flags, XShortVector, XIsSameOrPositive, xs);
        var ys = new int[pointCount];
        ReadCoordinates(data, position, flags, YShortVector, YIsSameOrPositive, ys);

        for (var i = 0; i < pointCount; i++)
        {
            points.Add(new GlyphPoint(xs[i], ys[i], (flags[i] & OnCurvePoint) != 0));
        }

        EnsureCoordinatesInRange(glyph, points, baseIndex);

        for (var i = 0; i < contourCount; i++)
        {
            contourEnds.Add(baseIndex + data.ReadUInt16(endPoints + (2L * i)));
        }
    }

    /// <summary>
    /// 解一组坐标增量（x 或 y），累加成绝对坐标；返回读完之后的位置。
    /// </summary>
    /// <remarks>增量最多 16384 个、每个绝对值不超过 32768，累加不会溢出 int。</remarks>
    private static long ReadCoordinates(FontTableReader data, long position, byte[] flags, byte shortVector, byte sameOrPositive, int[] coordinates)
    {
        var value = 0;
        for (var i = 0; i < flags.Length; i++)
        {
            var flag = flags[i];
            if ((flag & shortVector) != 0)
            {
                int delta = data.ReadUInt8(position++);
                value += (flag & sameOrPositive) != 0 ? delta : -delta;
            }
            else if ((flag & sameOrPositive) == 0)
            {
                value += data.ReadInt16(position);
                position += 2;
            }

            coordinates[i] = value;
        }

        return position;
    }

    private void AppendComposite(int glyph, FontTableReader data, int depth, List<GlyphPoint> points, List<int> contourEnds, ref int components)
    {
        if (depth >= FontLimits.MaxCompositeDepth)
        {
            throw new FontFormatException($"Glyph {glyph}: composite glyphs are nested deeper than {FontLimits.MaxCompositeDepth} levels (a component may refer to itself).");
        }

        var compositeStart = points.Count;
        var position = (long)GlyphHeaderSize;
        ushort flags;
        do
        {
            if (++components > FontLimits.MaxComponentsPerGlyph)
            {
                throw new FontFormatException($"Glyph {glyph}: more than {FontLimits.MaxComponentsPerGlyph} components.");
            }

            flags = data.ReadUInt16(position);
            int component = data.ReadUInt16(position + 2);
            position += 4;

            int argument1;
            int argument2;
            var xyValues = (flags & ArgsAreXyValues) != 0;
            if ((flags & ArgsAreWords) != 0)
            {
                argument1 = xyValues ? data.ReadInt16(position) : data.ReadUInt16(position);
                argument2 = xyValues ? data.ReadInt16(position + 2) : data.ReadUInt16(position + 2);
                position += 4;
            }
            else
            {
                argument1 = xyValues ? data.ReadInt8(position) : data.ReadUInt8(position);
                argument2 = xyValues ? data.ReadInt8(position + 1) : data.ReadUInt8(position + 1);
                position += 2;
            }

            var transform = ReadTransform(data, flags, ref position);

            var componentStart = points.Count;
            Append(component, depth + 1, points, contourEnds, ref components);
            TransformRange(points, componentStart, transform);

            Vector2 offset;
            if (xyValues)
            {
                offset = new Vector2(argument1, argument2);

                // 偏移默认不随分量缩放（Microsoft 的约定）；只有明确声明 SCALED_COMPONENT_OFFSET 时才一起变换。
                if ((flags & ScaledComponentOffset) != 0 && (flags & UnscaledComponentOffset) == 0)
                {
                    offset = Vector2.TransformNormal(offset, transform);
                }
            }
            else
            {
                offset = MatchPoints(glyph, points, compositeStart, componentStart, argument1, argument2);
            }

            TranslateRange(points, componentStart, offset);

            // 每个分量变换之后就检查：层层放大的组合字形在第一层越界时就结束，而不是等到最外层。
            EnsureCoordinatesInRange(glyph, points, componentStart);
        }
        while ((flags & MoreComponents) != 0);

        // 组合字形自己的指令（WE_HAVE_INSTRUCTIONS）用于微调，不画轮廓，不读。
    }

    /// <summary>
    /// 读分量的 2×2 变换：一个统一缩放、x/y 分别缩放，或完整的 2×2 矩阵（都是 F2DOT14）。
    /// </summary>
    /// <remarks>按规范，x' = xscale·x + scale10·y，y' = scale01·x + yscale·y。</remarks>
    private static Matrix3x2 ReadTransform(FontTableReader data, ushort flags, ref long position)
    {
        if ((flags & HasScale) != 0)
        {
            var scale = data.ReadF2Dot14(position);
            position += 2;
            return new Matrix3x2(scale, 0, 0, scale, 0, 0);
        }

        if ((flags & HasXyScale) != 0)
        {
            var xScale = data.ReadF2Dot14(position);
            var yScale = data.ReadF2Dot14(position + 2);
            position += 4;
            return new Matrix3x2(xScale, 0, 0, yScale, 0, 0);
        }

        if ((flags & HasTwoByTwo) != 0)
        {
            var xScale = data.ReadF2Dot14(position);
            var scale01 = data.ReadF2Dot14(position + 2);
            var scale10 = data.ReadF2Dot14(position + 4);
            var yScale = data.ReadF2Dot14(position + 6);
            position += 8;

            // Matrix3x2 是行向量约定：x' = M11·x + M21·y，y' = M12·x + M22·y。
            return new Matrix3x2(xScale, scale01, scale10, yScale, 0, 0);
        }

        return Matrix3x2.Identity;
    }

    /// <summary>
    /// 按点对齐：让组合字形已有的点 <paramref name="parentPoint"/> 与新分量的点 <paramref name="childPoint"/> 重合。
    /// </summary>
    private static Vector2 MatchPoints(int glyph, List<GlyphPoint> points, int compositeStart, int componentStart, int parentPoint, int childPoint)
    {
        var parentIndex = compositeStart + parentPoint;
        var childIndex = componentStart + childPoint;
        if (parentIndex >= componentStart || childIndex >= points.Count)
        {
            throw new FontFormatException($"Glyph {glyph}: a component anchors on point {parentPoint}/{childPoint}, which does not exist.");
        }

        var parent = points[parentIndex];
        var child = points[childIndex];
        return new Vector2(parent.X - child.X, parent.Y - child.Y);
    }

    /// <summary>
    /// 检查 [<paramref name="start"/>, 末尾) 的点都在 glyf 规定的 int16 坐标范围内。
    /// </summary>
    /// <remarks>
    /// 挡住「坐标炸弹」：点数有上限，但坐标没有的话，8 层各放大近 2 倍的组合字形、或一路累加的增量，
    /// 能把一个小字形变成跨越几百万像素的轮廓，展平时生成海量折线段。
    /// </remarks>
    private static void EnsureCoordinatesInRange(int glyph, List<GlyphPoint> points, int start)
    {
        for (var i = start; i < points.Count; i++)
        {
            var point = points[i];
            if (!(point.X >= FontLimits.MinGlyphCoordinate && point.X <= FontLimits.MaxGlyphCoordinate
                && point.Y >= FontLimits.MinGlyphCoordinate && point.Y <= FontLimits.MaxGlyphCoordinate))
            {
                throw new FontFormatException($"Glyph {glyph} has a point at ({point.X}, {point.Y}), outside the 16-bit coordinate range of TrueType outlines.");
            }
        }
    }

    private static void TransformRange(List<GlyphPoint> points, int start, Matrix3x2 transform)
    {
        if (transform.IsIdentity)
        {
            return;
        }

        for (var i = start; i < points.Count; i++)
        {
            var point = points[i];
            var moved = Vector2.Transform(new Vector2(point.X, point.Y), transform);
            points[i] = point with { X = moved.X, Y = moved.Y };
        }
    }

    private static void TranslateRange(List<GlyphPoint> points, int start, Vector2 offset)
    {
        if (offset == Vector2.Zero)
        {
            return;
        }

        for (var i = start; i < points.Count; i++)
        {
            var point = points[i];
            points[i] = point with { X = point.X + offset.X, Y = point.Y + offset.Y };
        }
    }
}
