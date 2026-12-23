// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Ppt.Geometry;

/// <summary>
/// Reads the geometry that a shape carries in its property table: vertices, segments, guide formulas, connection sites, text rectangles and
/// adjust handles (spec 22 section 6.4, T22.10.03). A shape whose segments ask for more vertices than there are keeps what is complete.
/// </summary>
internal sealed class CustomGeometryReader
{
    // Arcs start and end between whole units. Their paths count in finer units, so that a rounded point is within 1/512 unit of the exact one.
    private const int FineUnits = 256;
    private const int VertexSize = 8;
    private const int SegmentSize = 2;
    private const int HandleSize = 36;
    private const int RectangleSize = 16;
    private const int QuarterTurn = 5_400_000;

    private readonly OfficeArtProperties _properties;
    private readonly PptLimits _limits;
    private readonly GuideContext _context;
    private readonly double _width;
    private readonly double _height;
    private readonly List<GeometryGuide> _guides = [];
    private readonly Dictionary<(bool Horizontal, int Value), GeometryValue> _shapeCoordinates = [];
    private readonly Dictionary<(bool Horizontal, int Value), GeometryValue> _pathCoordinates = [];
    private readonly List<GeometryPath> _paths = [];
    private readonly List<(int X, int Y)> _segmentEnds = [];
    private double[] _values = [];
    private int _guideCount;
    private long _commandCount;
    private int _names;
    private int _scale = 1;
    private bool _exceeds;
    private string? _problem;

    private CustomGeometryReader(OfficeArtProperties properties, PptLimits limits, GuideContext context)
    {
        _properties = properties;
        _limits = limits;
        _context = context;
        _width = (double)context.Right - context.Left;
        _height = (double)context.Bottom - context.Top;
    }

    /// <summary>Reads the geometry of a shape.</summary>
    /// <param name="properties">The property tables of the shape.</param>
    /// <param name="width">The width of the shape in EMU, for the arcs that depend on the size.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="problem">What is wrong with the geometry, or <see langword="null"/>.</param>
    /// <returns>The geometry; <see langword="null"/> when the shape has no vertices or an empty coordinate space.</returns>
    internal static CustomGeometry? Read(OfficeArtProperties properties, double width, double height, PptLimits limits, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(limits);
        problem = null;
        if (!properties.TryGetArray(PropertyIds.Vertices, VertexSize, out OfficeArtArray vertices) || vertices.Count == 0)
        {
            return null;
        }

        GuideContext context = ReadContext(properties, width, height);
        if (context.Right <= context.Left || context.Bottom <= context.Top)
        {
            problem = "the coordinate space is empty";
            return null;
        }

        var reader = new CustomGeometryReader(properties, limits, context);
        CustomGeometry geometry = reader.Read(vertices);
        problem = reader._problem;
        return geometry;
    }

    private static GuideContext ReadContext(OfficeArtProperties properties, double width, double height)
    {
        int count = 0;
        for (int i = 0; i < 8; i++)
        {
            if (properties.Has((ushort)(PropertyIds.AdjustValue + i)))
            {
                count = i + 1;
            }
        }

        int[] adjusts = new int[count];
        for (int i = 0; i < count; i++)
        {
            adjusts[i] = properties.GetInt32((ushort)(PropertyIds.AdjustValue + i), 0);
        }

        return new GuideContext(
            properties.GetInt32(PropertyIds.GeometryLeft, 0),
            properties.GetInt32(PropertyIds.GeometryTop, 0),
            properties.GetInt32(PropertyIds.GeometryRight, 21600),
            properties.GetInt32(PropertyIds.GeometryBottom, 21600))
        {
            Adjusts = adjusts,
            LimitX = properties.GetInt32(PropertyIds.LimitX, int.MinValue),
            LimitY = properties.GetInt32(PropertyIds.LimitY, int.MinValue),
            HasLine = properties.GetBoolean(PropertyIds.LineBooleans, 3) ?? true,
            LineWidth = properties.GetInt32(PropertyIds.LineWidth, 9525),
            ShapeWidth = width,
            ShapeHeight = height,
        };
    }

    private CustomGeometry Read(in OfficeArtArray vertices)
    {
        GeometryGuide[] adjusts = ReadGuides();
        bool hasSegments = _properties.TryGetArray(PropertyIds.SegmentInfo, SegmentSize, out OfficeArtArray segments) && segments.Count > 0;
        if (hasSegments)
        {
            ReadSegments(vertices, segments);
        }
        else
        {
            ReadShapePath(vertices);
        }

        List<ConnectionSite> sites = ReadSites(vertices, hasSegments);
        GeometryTextRect text = ReadTextRectangle();
        List<AdjustHandle> handles = ReadHandles(adjusts.Length);
        return new CustomGeometry(adjusts, _guides, handles, sites, text, _paths) { ExceedsLimit = _exceeds };
    }

    private GeometryGuide[] ReadGuides()
    {
        int adjustCount = _context.Adjusts.Count;
        if (_properties.TryGetArray(PropertyIds.Guides, BinaryGuide.Size, out OfficeArtArray array))
        {
            // References have room for 128 formulas; nothing can refer to the ones after them.
            _guideCount = Math.Min(array.Count, GuideFormulaConverter.MaxBinaryGuides);
            var formulas = new BinaryGuide[_guideCount];
            for (int i = 0; i < formulas.Length; i++)
            {
                formulas[i] = BinaryGuide.Read(array[i]);
                adjustCount = Math.Max(adjustCount, Math.Max(AdjustOf(formulas[i].A), Math.Max(AdjustOf(formulas[i].B), AdjustOf(formulas[i].C))));
            }

            _values = GuideFormulaConverter.Evaluate(formulas, _context);
            _guides.AddRange(GuideFormulaConverter.ToModel(formulas, _context));
        }

        var adjusts = new GeometryGuide[adjustCount];
        for (int i = 0; i < adjusts.Length; i++)
        {
            int value = i < _context.Adjusts.Count ? _context.Adjusts[i] : 0;
            adjusts[i] = new GeometryGuide(GuideFormulaConverter.AdjustNameOf(i + 1), new GuideFormula(GuideOperator.Value, GeometryValue.Of(value), null, null));
        }

        return adjusts;
    }

    private static int AdjustOf(BinaryOperand operand)
    {
        return operand is { IsReference: true, Value: >= BinaryOperand.FirstAdjust and < BinaryOperand.FirstAdjust + 8 } ? operand.Value - BinaryOperand.FirstAdjust + 1 : 0;
    }

    // MSOSHAPEPATH ([MS-ODRAW] 2.4.7) as PowerPoint draws it: without segments the vertices are one path of lines or curves, closed or open.
    private void ReadShapePath(in OfficeArtArray vertices)
    {
        uint kind = _properties.GetUInt32(PropertyIds.ShapePath, 1);
        var path = new PathState(this, vertices, 1);
        path.MoveTo();
        if (kind is 2 or 3)
        {
            path.CurvesTo((vertices.Count - 1) / 3);
        }
        else
        {
            path.LinesTo(vertices.Count - 1);
        }

        if (kind is 1 or 3)
        {
            path.Close();
        }

        path.End();
    }

    private void ReadSegments(in OfficeArtArray vertices, in OfficeArtArray segments)
    {
        bool fine = false;
        for (int i = 0; i < segments.Count && !fine; i++)
        {
            ushort info = BinaryPrimitives.ReadUInt16LittleEndian(segments[i]);
            fine = info >> 13 == 5 && ((info >> 8) & 0x1F) is >= 1 and <= 8;
        }

        _scale = fine ? FineUnits : 1;
        var path = new PathState(this, vertices, _scale);
        for (int i = 0; i < segments.Count && !path.IsStopped; i++)
        {
            ushort info = BinaryPrimitives.ReadUInt16LittleEndian(segments[i]);
            int count = info & 0x1FFF;
            switch (info >> 13)
            {
                case 0:
                    path.LinesTo(count);
                    break;
                case 1:
                    path.CurvesTo(count);
                    break;
                case 2:
                    path.MoveTo();
                    break;
                case 3:
                    path.Close();
                    break;
                case 4:
                    path.End();
                    break;
                case 5:
                    path.Escape((info >> 8) & 0x1F, info & 0xFF);
                    break;
                default:
                    path.Skip(info & 0xFF);
                    break;
            }
        }

        path.End();
    }

    private List<ConnectionSite> ReadSites(in OfficeArtArray vertices, bool hasSegments)
    {
        var sites = new List<ConnectionSite>();
        switch (_properties.GetUInt32(PropertyIds.ConnectionSiteKind, 1))
        {
            case 0:
                break;
            case 1:
                for (int i = 0; i < (hasSegments ? _segmentEnds.Count : vertices.Count) && AddSite(sites, hasSegments ? _segmentEnds[i] : vertices.GetPoint(i), 0); i++)
                {
                }

                break;
            case 2:
                if (_properties.TryGetArray(PropertyIds.ConnectionSites, VertexSize, out OfficeArtArray points))
                {
                    _ = _properties.TryGetArray(PropertyIds.ConnectionSiteDirections, 4, out OfficeArtArray directions);
                    for (int i = 0; i < points.Count; i++)
                    {
                        long angle = i < directions.Count ? ToModelAngle(BinaryPrimitives.ReadInt32LittleEndian(directions[i])) : 0;
                        if (!AddSite(sites, points.GetPoint(i), angle))
                        {
                            break;
                        }
                    }
                }

                break;
            default:
                AddSite(sites, 0, "r", "vc");
                AddSite(sites, QuarterTurn, "hc", "b");
                AddSite(sites, 2 * QuarterTurn, "l", "vc");
                AddSite(sites, 3 * QuarterTurn, "hc", "t");
                break;
        }

        return sites;
    }

    private static void AddSite(List<ConnectionSite> sites, long angle, string x, string y)
    {
        sites.Add(new ConnectionSite(GeometryValue.Of(angle), new GeometryPoint(GeometryValue.Guide(x), GeometryValue.Guide(y))));
    }

    private bool AddSite(List<ConnectionSite> sites, (int X, int Y) point, long angle)
    {
        // Two coordinates need up to four guides.
        if (sites.Count >= _limits.MaxGeometryConnectionSites || _guides.Count + 4 > _limits.MaxGeometryGuides)
        {
            _exceeds = true;
            return false;
        }

        sites.Add(new ConnectionSite(GeometryValue.Of(angle), ToShapePoint(point)));
        return true;
    }

    // Two or three rectangles are alternatives for other text directions and adjust values; PowerPoint takes the first when it converts.
    private GeometryTextRect ReadTextRectangle()
    {
        if (!_properties.TryGetArray(PropertyIds.TextRectangles, RectangleSize, out OfficeArtArray rectangles) || rectangles.Count == 0)
        {
            return new GeometryTextRect(GeometryValue.Guide("l"), GeometryValue.Guide("t"), GeometryValue.Guide("r"), GeometryValue.Guide("b"));
        }

        ReadOnlySpan<byte> bytes = rectangles[0];
        return new GeometryTextRect(
            ToShapeCoordinate(BinaryPrimitives.ReadInt32LittleEndian(bytes), true),
            ToShapeCoordinate(BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]), false),
            ToShapeCoordinate(BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]), true),
            ToShapeCoordinate(BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]), false));
    }

    private List<AdjustHandle> ReadHandles(int adjustCount)
    {
        var handles = new List<AdjustHandle>();
        if (!_properties.TryGetArray(PropertyIds.AdjustHandles, HandleSize, out OfficeArtArray array))
        {
            return handles;
        }

        for (int i = 0; i < array.Count; i++)
        {
            // A position needs up to eight guides.
            if (handles.Count >= _limits.MaxGeometryHandles || _guides.Count + 8 > _limits.MaxGeometryGuides)
            {
                _exceeds = true;
                break;
            }

            if (ToHandle(array[i], adjustCount) is { } handle)
            {
                handles.Add(handle);
            }
        }

        return handles;
    }

    // ADJH ([MS-ODRAW] 2.2.57). A handle that maps the whole space to a range has no counterpart in the model and stays in the property.
    private AdjustHandle? ToHandle(ReadOnlySpan<byte> bytes, int adjustCount)
    {
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if ((flags & 0x10) != 0)
        {
            return null;
        }

        uint first = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        uint second = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        string? firstGuide = AdjustGuideOf(first, adjustCount);
        string? secondGuide = AdjustGuideOf(second, adjustCount);
        if (firstGuide is null && secondGuide is null)
        {
            return null;
        }

        if ((flags & 0x08) != 0)
        {
            return ToPolarHandle(bytes, flags, first, second, firstGuide, secondGuide);
        }

        bool isPinned = (flags & 0x20) != 0;
        bool isSwitched = (flags & 0x04) != 0;
        GeometryValue x = ToHandlePosition(first, !isSwitched, (flags & 0x01) != 0);
        GeometryValue y = ToHandlePosition(second, isSwitched, (flags & 0x02) != 0);
        GeometryValue? minX = Bound(bytes, 20, flags, 0x080, isPinned && firstGuide is not null);
        GeometryValue? maxX = Bound(bytes, 24, flags, 0x100, isPinned && firstGuide is not null);
        GeometryValue? minY = Bound(bytes, 28, flags, 0x200, isPinned && secondGuide is not null);
        GeometryValue? maxY = Bound(bytes, 32, flags, 0x400, isPinned && secondGuide is not null);
        return isSwitched
            ? new XYHandle(new GeometryPoint(y, x), secondGuide, minY, maxY, firstGuide, minX, maxX)
            : new XYHandle(new GeometryPoint(x, y), firstGuide, minX, maxX, secondGuide, minY, maxY);
    }

    // The radius is a length of the coordinate space and the angle has 16.16 degrees, so the handle gets a position but the model moves it by
    // the radius only; an angle in other units has no limits that the model could state.
    private PolarHandle? ToPolarHandle(ReadOnlySpan<byte> bytes, uint flags, uint radius, uint angle, string? radiusGuide, string? angleGuide)
    {
        int originX = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
        int originY = BinaryPrimitives.ReadInt32LittleEndian(bytes[16..]);
        GeometryValue r = SourceOf(radius, true);
        GeometryValue modelAngle = AddGuide(GuideOperator.MultiplyDivide, SourceOf(angle, false), GeometryValue.Of(60000), GeometryValue.Of(65536));
        GeometryValue dx = AddGuide(GuideOperator.Cosine, r, modelAngle, null);
        GeometryValue dy = AddGuide(GuideOperator.Sine, r, modelAngle, null);
        GeometryValue centerX = Reference(originX, (flags & 0x800) != 0);
        GeometryValue centerY = Reference(originY, (flags & 0x1000) != 0);
        GeometryValue x = AddGuide(GuideOperator.AddSubtract, centerX, dx, GeometryValue.Of(_context.Left));
        GeometryValue y = AddGuide(GuideOperator.AddSubtract, centerY, dy, GeometryValue.Of(_context.Top));
        bool isPinned = (flags & 0x2000) != 0 && radiusGuide is not null;
        return new PolarHandle(
            new GeometryPoint(
                AddGuide(GuideOperator.MultiplyDivide, x, GeometryValue.Guide("w"), GeometryValue.Of((long)_width)),
                AddGuide(GuideOperator.MultiplyDivide, y, GeometryValue.Guide("h"), GeometryValue.Of((long)_height))),
            radiusGuide,
            Bound(bytes, 20, flags, 0x080, isPinned),
            Bound(bytes, 24, flags, 0x100, isPinned),
            angleGuide,
            null,
            null);
    }

    private static string? AdjustGuideOf(uint position, int adjustCount)
    {
        return position is >= 0x100 and <= 0x107 && position - 0x100 < adjustCount ? GuideFormulaConverter.AdjustNameOf((int)(position - 0x100) + 1) : null;
    }

    private GeometryValue? Bound(ReadOnlySpan<byte> bytes, int offset, uint flags, uint guideFlag, bool isPresent)
    {
        int value = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
        return !isPresent || value is int.MinValue or int.MaxValue ? null : Reference(value, (flags & guideFlag) != 0);
    }

    private GeometryValue Reference(int value, bool isGuide)
    {
        return !isGuide ? GeometryValue.Of(value) : value >= 3 && value - 3 < _guideCount ? GuideValue(value - 3) : GeometryValue.Of(0);
    }

    // The value of apX or apY in the coordinate space.
    private GeometryValue SourceOf(uint position, bool horizontal)
    {
        int near = horizontal ? _context.Left : _context.Top;
        int far = horizontal ? _context.Right : _context.Bottom;
        return position switch
        {
            0 => GeometryValue.Of(near),
            1 => GeometryValue.Of(far),
            2 => GeometryValue.Of(((long)near + far) / 2),
            >= 3 and <= 0x82 when position - 3 < _guideCount => GuideValue((int)position - 3),
            >= 0x100 and <= 0x107 when position - 0x100 < _context.Adjusts.Count => GeometryValue.Guide(GuideFormulaConverter.AdjustNameOf((int)(position - 0x100) + 1)),
            _ => GeometryValue.Of(0),
        };
    }

    private GeometryValue ToHandlePosition(uint position, bool horizontal, bool isInverted)
    {
        long near = horizontal ? _context.Left : _context.Top;
        long far = horizontal ? _context.Right : _context.Bottom;
        GeometryValue source = SourceOf(position, horizontal);
        GeometryValue distance = isInverted
            ? AddGuide(GuideOperator.AddSubtract, GeometryValue.Of(far - near), GeometryValue.Of(0), source)
            : near == 0 ? source : AddGuide(GuideOperator.AddSubtract, source, GeometryValue.Of(0), GeometryValue.Of(near));
        return AddGuide(GuideOperator.MultiplyDivide, distance, GeometryValue.Guide(horizontal ? "w" : "h"), GeometryValue.Of((long)(horizontal ? _width : _height)));
    }

    private static GeometryValue GuideValue(int index)
    {
        return GeometryValue.Guide(GuideFormulaConverter.NameOf(index));
    }

    private static long ToModelAngle(int fixedDegrees)
    {
        return (long)Math.Round(fixedDegrees * 60000d / 65536, MidpointRounding.AwayFromZero);
    }

    private GeometryValue AddGuide(GuideOperator op, GeometryValue a, GeometryValue? b, GeometryValue? c)
    {
        string name = "T" + _names.ToString(CultureInfo.InvariantCulture);
        _names++;
        _guides.Add(new GeometryGuide(name, new GuideFormula(op, a, b, c)));
        return GeometryValue.Guide(name);
    }

    private GeometryPoint ToShapePoint((int X, int Y) point)
    {
        return new GeometryPoint(ToShapeCoordinate(point.X, true), ToShapeCoordinate(point.Y, false));
    }

    private GeometryValue ToShapeCoordinate(int value, bool horizontal)
    {
        if (_shapeCoordinates.TryGetValue((horizontal, value), out GeometryValue known))
        {
            return known;
        }

        long near = horizontal ? _context.Left : _context.Top;
        long extent = (long)(horizontal ? _width : _height);
        GeometryValue result;
        if (TryGetGuide(value, out int guide))
        {
            GeometryValue distance = near == 0 ? GuideValue(guide) : AddGuide(GuideOperator.AddSubtract, GuideValue(guide), GeometryValue.Of(0), GeometryValue.Of(near));
            result = AddGuide(GuideOperator.MultiplyDivide, distance, GeometryValue.Guide(horizontal ? "w" : "h"), GeometryValue.Of(extent));
        }
        else
        {
            long distance = value - near;
            result = distance == 0
                ? GeometryValue.Guide(horizontal ? "l" : "t")
                : distance == extent
                    ? GeometryValue.Guide(horizontal ? "r" : "b")
                    : AddGuide(GuideOperator.MultiplyDivide, GeometryValue.Of(distance), GeometryValue.Guide(horizontal ? "w" : "h"), GeometryValue.Of(extent));
        }

        _shapeCoordinates.Add((horizontal, value), result);
        return result;
    }

    private GeometryValue ToPathCoordinate(int value, bool horizontal)
    {
        long near = horizontal ? _context.Left : _context.Top;
        if (!TryGetGuide(value, out int guide))
        {
            return GeometryValue.Of((value - near) * _scale);
        }

        if (near == 0 && _scale == 1)
        {
            return GuideValue(guide);
        }

        // At most two guides for each axis of each of the 128 formulas.
        if (!_pathCoordinates.TryGetValue((horizontal, value), out GeometryValue result))
        {
            result = near == 0 ? GuideValue(guide) : AddGuide(GuideOperator.AddSubtract, GuideValue(guide), GeometryValue.Of(0), GeometryValue.Of(near));
            if (_scale != 1)
            {
                result = AddGuide(GuideOperator.MultiplyDivide, result, GeometryValue.Of(_scale), GeometryValue.Of(1));
            }

            _pathCoordinates.Add((horizontal, value), result);
        }

        return result;
    }

    // Values from 0x80000000 refer to the formulas; one without a formula behind it is a coordinate far outside, which PowerPoint reads as 0.
    private bool TryGetGuide(int value, out int index)
    {
        index = value - int.MinValue;
        return index >= 0 && index < _guideCount;
    }

    private double Number(int value, bool horizontal)
    {
        double near = horizontal ? _context.Left : _context.Top;
        return (TryGetGuide(value, out int guide) ? _values[guide] : value) - near;
    }

    // Collects the commands of the path that is being read.
    private sealed class PathState
    {
        private readonly CustomGeometryReader _owner;
        private readonly OfficeArtArray _vertices;
        private readonly int _scale;
        private List<PathCommand> _commands = [];
        private int _next;
        private bool _noFill;
        private bool _noLine;
        private (double X, double Y) _start;
        private (double X, double Y) _current;

        internal PathState(CustomGeometryReader owner, OfficeArtArray vertices, int scale)
        {
            _owner = owner;
            _vertices = vertices;
            _scale = scale;
        }

        internal bool IsStopped { get; private set; }

        internal void MoveTo()
        {
            if (Take(1, out int first))
            {
                Add(new MoveToCommand(Point(first)));
                _start = _current = Numbers(first);
                AddEnd(first);
            }
        }

        internal void LinesTo(int count)
        {
            for (int i = 0; i < count && Take(1, out int first); i++)
            {
                LineTo(first);
            }
        }

        internal void CurvesTo(int count)
        {
            for (int i = 0; i < count && Take(3, out int first); i++)
            {
                EnsureStarted(first);
                Add(new CubicBezierToCommand(Point(first), Point(first + 1), Point(first + 2)));
                _current = Numbers(first + 2);
                AddEnd(first + 2);
            }
        }

        internal void Close()
        {
            if (_commands.Count > 0)
            {
                Add(new CloseCommand());
                _current = _start;
            }
        }

        internal void End()
        {
            if (_commands.Count > 0)
            {
                if (_owner._paths.Count >= _owner._limits.MaxGeometryPaths)
                {
                    Stop();
                }
                else
                {
                    _owner._paths.Add(new GeometryPath(
                        (long)_owner._width * _scale,
                        (long)_owner._height * _scale,
                        _noFill ? PathFillMode.None : PathFillMode.Normal,
                        !_noLine,
                        true,
                        _commands));
                    _commands = [];
                }
            }

            _noFill = false;
            _noLine = false;
        }

        internal void Skip(int count)
        {
            _ = Take(count, out _);
        }

        // MSOPATHESCAPE ([MS-ODRAW] 2.4.31).
        internal void Escape(int code, int count)
        {
            switch (code)
            {
                case 1:
                case 2:
                    AngleEllipses(count / 3, code == 2);
                    break;
                case >= 3 and <= 6:
                    Arcs(count / 4, code is 4 or 6, code >= 5);
                    break;
                case 7:
                case 8:
                    Quadrants(count, code == 7);
                    break;
                case 9:
                    Quadratics(count);
                    break;
                case 10:
                    _noFill |= _commands.Count > 0;
                    break;
                case 11:
                    _noLine |= _commands.Count > 0;
                    break;
                case >= 12 and <= 20:
                    // How an editor treats the point before it.
                    break;
                default:
                    Skip(count);
                    break;
            }
        }

        private void AngleEllipses(int count, bool startsNew)
        {
            for (int i = 0; i < count && Take(3, out int first); i++)
            {
                (int startAngle, int swing) = _vertices.GetPoint(first + 2);
                (int radiusX, int radiusY) = _vertices.GetPoint(first + 1);
                Arc(ArcConversion.FromAngles(Numbers(first), (Radius(radiusX), Radius(radiusY)), Angle(startAngle), Angle(swing)), startsNew);
            }
        }

        private void Arcs(int count, bool startsNew, bool clockwise)
        {
            for (int i = 0; i < count && Take(4, out int first); i++)
            {
                (double left, double top) = Numbers(first);
                (double right, double bottom) = Numbers(first + 1);
                Arc(ArcConversion.FromRays((left, top, right, bottom), Numbers(first + 2), Numbers(first + 3), clockwise), startsNew);
            }
        }

        // The quadrants of one escape take turns: the first leaves along one axis, the next along the other.
        private void Quadrants(int count, bool startsHorizontal)
        {
            for (int i = 0; i < count && Take(1, out int first); i++)
            {
                (double x, double y) = Numbers(first);
                double radiusX = Math.Abs(x - _current.X);
                double radiusY = Math.Abs(y - _current.Y);
                if (_commands.Count == 0 || radiusX == 0 || radiusY == 0)
                {
                    LineTo(first);
                    continue;
                }

                long start;
                long end;
                if (startsHorizontal == (i % 2 == 0))
                {
                    start = y > _current.Y ? 3 * QuarterTurn : QuarterTurn;
                    end = x > _current.X ? (y > _current.Y ? 4 * QuarterTurn : 0) : 2 * QuarterTurn;
                }
                else
                {
                    start = x > _current.X ? 2 * QuarterTurn : (y > _current.Y ? 0 : 4 * QuarterTurn);
                    end = y > _current.Y ? QuarterTurn : 3 * QuarterTurn;
                }

                Add(new ArcToCommand(Fine(radiusX), Fine(radiusY), GeometryValue.Of(start), GeometryValue.Of(end - start)));
                _current = (x, y);
                AddEnd(first);
            }
        }

        private void Quadratics(int count)
        {
            for (int i = 0; i + 1 < count && Take(2, out int first); i += 2)
            {
                EnsureStarted(first);
                Add(new QuadraticBezierToCommand(Point(first), Point(first + 1)));
                _current = Numbers(first + 1);
                AddEnd(first + 1);
            }

            LinesTo(count % 2);
        }

        private void Arc(in ModelArc arc, bool startsNew)
        {
            var start = new GeometryPoint(Fine(arc.StartX), Fine(arc.StartY));
            if (startsNew || _commands.Count == 0)
            {
                Add(new MoveToCommand(start));
                _start = (arc.StartX, arc.StartY);
            }
            else
            {
                Add(new LineToCommand(start));
            }

            _current = (arc.StartX, arc.StartY);
            AddEnd(_current);
            if (arc.WidthRadius <= 0 || arc.HeightRadius <= 0 || arc.SwingAngle == 0)
            {
                return;
            }

            Add(new ArcToCommand(Fine(arc.WidthRadius), Fine(arc.HeightRadius), GeometryValue.Of(arc.StartAngle), GeometryValue.Of(arc.SwingAngle)));
            AddQuadrantEnds(arc);
            var segments = new List<EvaluatedSegment>();
            _current = ArcConverter.Append(segments, arc.StartX, arc.StartY, arc.WidthRadius, arc.HeightRadius, arc.StartAngle, arc.SwingAngle);
            AddEnd(_current);
        }

        // PowerPoint divides an arc where it crosses the axes of its ellipse, and each part ends in a connection site.
        private void AddQuadrantEnds(in ModelArc arc)
        {
            (double x, double y) = ArcConversion.PointInDirection(arc.WidthRadius, arc.HeightRadius, ToRadians(arc.StartAngle));
            (double centerX, double centerY) = (arc.StartX - x, arc.StartY - y);
            long end = arc.StartAngle + arc.SwingAngle;
            long step = arc.SwingAngle > 0 ? QuarterTurn : -QuarterTurn;
            long angle = (long)(arc.SwingAngle > 0 ? Math.Floor((double)arc.StartAngle / QuarterTurn) : Math.Ceiling((double)arc.StartAngle / QuarterTurn)) * QuarterTurn;
            for (angle += step; arc.SwingAngle > 0 ? angle < end : angle > end; angle += step)
            {
                (x, y) = ArcConversion.PointInDirection(arc.WidthRadius, arc.HeightRadius, ToRadians(angle));
                AddEnd((centerX + x, centerY + y));
            }
        }

        private static double ToRadians(long angle)
        {
            return angle * Math.PI / (2 * QuarterTurn);
        }

        private void AddEnd(int vertex)
        {
            if (_owner._segmentEnds.Count <= _owner._limits.MaxGeometryConnectionSites)
            {
                _owner._segmentEnds.Add(_vertices.GetPoint(vertex));
            }
        }

        private void AddEnd((double X, double Y) point)
        {
            if (_owner._segmentEnds.Count <= _owner._limits.MaxGeometryConnectionSites)
            {
                const double Largest = 1 << 30;
                _owner._segmentEnds.Add((
                    (int)Math.Clamp(Math.Round(point.X + _owner._context.Left), -Largest, Largest),
                    (int)Math.Clamp(Math.Round(point.Y + _owner._context.Top), -Largest, Largest)));
            }
        }

        private void LineTo(int vertex)
        {
            if (!EnsureStarted(vertex))
            {
                Add(new LineToCommand(Point(vertex)));
                AddEnd(vertex);
            }

            _current = Numbers(vertex);
        }

        // A path that starts without a move starts at its first point.
        private bool EnsureStarted(int vertex)
        {
            if (_commands.Count > 0)
            {
                return false;
            }

            Add(new MoveToCommand(Point(vertex)));
            _start = _current = Numbers(vertex);
            AddEnd(vertex);
            return true;
        }

        private bool Take(int count, out int first)
        {
            first = _next;
            if (IsStopped)
            {
                return false;
            }

            if (_vertices.Count - _next < count)
            {
                IsStopped = true;
                _owner._problem ??= "the segments need more vertices than there are";
                return false;
            }

            _next += count;
            return true;
        }

        private void Add(PathCommand command)
        {
            if (_owner._commandCount >= _owner._limits.MaxGeometryPathCommands)
            {
                Stop();
                return;
            }

            _owner._commandCount++;
            _commands.Add(command);
        }

        private void Stop()
        {
            IsStopped = true;
            _owner._exceeds = true;
        }

        private GeometryPoint Point(int vertex)
        {
            (int x, int y) = _vertices.GetPoint(vertex);
            return new GeometryPoint(_owner.ToPathCoordinate(x, true), _owner.ToPathCoordinate(y, false));
        }

        private (double X, double Y) Numbers(int vertex)
        {
            (int x, int y) = _vertices.GetPoint(vertex);
            return (_owner.Number(x, true), _owner.Number(y, false));
        }

        private double Radius(int value)
        {
            return _owner.TryGetGuide(value, out int guide) ? _owner._values[guide] : value;
        }

        private int Angle(int value)
        {
            return _owner.TryGetGuide(value, out int guide) ? (int)Math.Clamp(_owner._values[guide], int.MinValue, int.MaxValue) : value;
        }

        // The numbers come from formulas too, so they are kept within what a value of the model may hold.
        private GeometryValue Fine(double value)
        {
            double scaled = Math.Round(value * _scale, MidpointRounding.AwayFromZero);
            return GeometryValue.Of((long)Math.Clamp(scaled, -GeometryValue.MaxLiteralMagnitude, GeometryValue.MaxLiteralMagnitude));
        }
    }
}
