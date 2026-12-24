// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Geometry;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Turns a geometry into a shape type with adjust values, or into the vertices, segments and formulas of a shape without a type: the inverse of <see cref="AdjustValueMap"/> and
/// <see cref="CustomGeometryReader"/> (spec 22, section 6.4, FR-PPT-323, FR-PPT-357).
/// </summary>
/// <remarks>
/// <para>
/// <b>Presets</b> without a type, or with adjust values that the type cannot have, are written as they look at the size of the shape.
/// </para>
/// <para>
/// <b>Custom geometry</b> whose points name guides keeps the guides as formulas when all of them have a counterpart and the formulas give the same points. Otherwise the points are written
/// as they are at the size of the shape. Adjust handles are not written: a handle of the format names formulas by their position, which has changed.
/// </para>
/// </remarks>
internal static class GeometryPropertyWriter
{
    private const ushort NotPrimitive = 0;
    private const uint ComplexPath = 4;
    private const int PointSize = 8;
    private const int SegmentSize = 2;
    private const int MaxElements = ushort.MaxValue;
    private const int MaxCoordinate = int.MaxValue / 2;
    private const ushort MoveSegment = 0x4000;
    private const ushort CurveSegment = 0x2000;
    private const ushort CloseSegment = 0x6001;
    private const ushort EndSegment = 0x8000;
    private const ushort NoFillSegment = 0xAA00;
    private const ushort NoLineSegment = 0xAB00;
    private const int MaxSegmentCount = 0x1FFF;

    // The name of the formula that repeats an adjust value or a built-in guide; no guide of a file has it, because names have no spaces.
    private const string DirectPrefix = "point of ";

    /// <summary>Writes a geometry.</summary>
    /// <param name="target">The properties of the shape.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="width">The width of the shape before it is turned, in EMU.</param>
    /// <param name="height">The height, in EMU.</param>
    /// <param name="cancellation">Stops the evaluation of the geometry.</param>
    /// <returns>The shape type.</returns>
    internal static ushort Write(OfficeArtPropertyWriter target, ShapeGeometry geometry, Length width, Length height, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(geometry);
        if (geometry is PresetGeometry preset && TryWritePreset(target, preset, width, height, out ushort type))
        {
            return type;
        }

        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, width, height, cancellationToken: cancellation);
        (long spaceWidth, long spaceHeight) = GetSpace(geometry as CustomGeometry, width, height);
        var outline = new Outline();
        if (geometry is not CustomGeometry custom || !TryWriteFormulas(target, custom, evaluated, width, height, spaceWidth, spaceHeight, outline))
        {
            outline = new Outline();
            AddPoints(outline, evaluated, Scale(spaceWidth, width.Emu), Scale(spaceHeight, height.Emu));
        }

        if (outline.Points.Count == 0 || outline.Points.Count > MaxElements || outline.Segments.Count > MaxElements)
        {
            // Nothing to draw, or more than an array of the format holds.
            return 1;
        }

        target.Set(PropertyIds.GeometryRight, (int)spaceWidth);
        target.Set(PropertyIds.GeometryBottom, (int)spaceHeight);
        target.Set(PropertyIds.ShapePath, ComplexPath);
        target.SetArray(PropertyIds.Vertices, PointSize, ToBytes(outline.Points));
        byte[] segments = new byte[outline.Segments.Count * SegmentSize];
        for (int i = 0; i < outline.Segments.Count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(segments.AsSpan(i * SegmentSize), outline.Segments[i]);
        }

        target.SetArray(PropertyIds.SegmentInfo, SegmentSize, segments);
        WriteSites(target, evaluated, Scale(spaceWidth, width.Emu), Scale(spaceHeight, height.Emu));
        WriteTextRectangle(target, evaluated.TextRect, Scale(spaceWidth, width.Emu), Scale(spaceHeight, height.Emu), spaceWidth, spaceHeight);
        return NotPrimitive;
    }

    /// <summary>Writes the adjust values of a shape type.</summary>
    /// <param name="target">The properties of the shape.</param>
    /// <param name="values">The values; <see langword="null"/> stands for the default.</param>
    internal static void WriteAdjusts(OfficeArtPropertyWriter target, ReadOnlySpan<int?> values)
    {
        ArgumentNullException.ThrowIfNull(target);
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is { } value)
            {
                target.Set((ushort)(PropertyIds.AdjustValue + i), value);
            }
        }
    }

    private static bool TryWritePreset(OfficeArtPropertyWriter target, PresetGeometry preset, Length width, Length height, out ushort type)
    {
        type = 1;
        if (preset.Preset == PresetShape.Unknown)
        {
            // Nobody knows what it looks like; the model draws a rectangle too.
            return true;
        }

        if (!MsosptMap.TryGetValue(preset.Preset, out type) || !AdjustValueMap.TryInvert(type, preset.GetAdjustment, width.Emu, height.Emu, out int?[] values))
        {
            return false;
        }

        var covered = new HashSet<string>(StringComparer.Ordinal);
        if (AdjustValueMap.TryGet(type, out AdjustRow? row))
        {
            foreach (GeometryGuide guide in AdjustValueMap.ToGuides(type, new long[row.Guides.Length]))
            {
                _ = covered.Add(guide.Name);
            }
        }

        PresetGeometry standard = preset.WithDefaultAdjustments();
        foreach (GeometryGuide declared in preset.Adjustments)
        {
            if (!covered.Contains(declared.Name) && preset.HasAdjustment(declared.Name) && preset.GetAdjustment(declared.Name) != standard.GetAdjustment(declared.Name))
            {
                return false;
            }
        }

        WriteAdjusts(target, values);
        return true;
    }

    // The space of the paths when they have one in common, else the size of the shape in EMU.
    private static (long Width, long Height) GetSpace(CustomGeometry? geometry, Length width, Length height)
    {
        long spaceWidth = 0;
        long spaceHeight = 0;
        if (geometry is { Paths: { Count: > 0 } paths })
        {
            spaceWidth = paths[0].Width;
            spaceHeight = paths[0].Height;
            foreach (GeometryPath path in paths)
            {
                if (path.Width != spaceWidth || path.Height != spaceHeight)
                {
                    spaceWidth = 0;
                    spaceHeight = 0;
                    break;
                }
            }
        }

        return (Pick(spaceWidth, width.Emu), Pick(spaceHeight, height.Emu));

        static long Pick(long stated, long size)
        {
            return stated is > 0 and <= MaxCoordinate ? stated : Math.Clamp(size, 1, MaxCoordinate);
        }
    }

    private static double Scale(long space, long size)
    {
        return size <= 0 ? 1 : space / (double)size;
    }

    private static int ToCoordinate(double value)
    {
        return double.IsNaN(value) ? 0 : (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), -MaxCoordinate, MaxCoordinate);
    }

    private static byte[] ToBytes(List<(int X, int Y)> points)
    {
        byte[] bytes = new byte[points.Count * PointSize];
        for (int i = 0; i < points.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * PointSize), points[i].X);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((i * PointSize) + sizeof(int)), points[i].Y);
        }

        return bytes;
    }

    private static void AddPoints(Outline outline, EvaluatedGeometry geometry, double scaleX, double scaleY)
    {
        foreach (EvaluatedPath path in geometry.Paths)
        {
            (double X, double Y) current = default;
            foreach (EvaluatedSegment segment in path.Segments)
            {
                switch (segment.Kind)
                {
                    case SegmentKind.MoveTo:
                        outline.Move(Point(segment.X1, segment.Y1));
                        current = (segment.X1, segment.Y1);
                        break;
                    case SegmentKind.LineTo:
                        outline.Line(Point(segment.X1, segment.Y1));
                        current = (segment.X1, segment.Y1);
                        break;
                    case SegmentKind.QuadTo:
                        // A quadratic curve as a cubic one.
                        outline.Curve(
                            Point(current.X + ((segment.X1 - current.X) * 2 / 3), current.Y + ((segment.Y1 - current.Y) * 2 / 3)),
                            Point(segment.X2 + ((segment.X1 - segment.X2) * 2 / 3), segment.Y2 + ((segment.Y1 - segment.Y2) * 2 / 3)),
                            Point(segment.X2, segment.Y2));
                        current = (segment.X2, segment.Y2);
                        break;
                    case SegmentKind.CubicTo:
                        outline.Curve(Point(segment.X1, segment.Y1), Point(segment.X2, segment.Y2), Point(segment.X3, segment.Y3));
                        current = (segment.X3, segment.Y3);
                        break;
                    default:
                        outline.Close();
                        break;
                }
            }

            outline.End(path.Fill == PathFillMode.None, !path.Stroke);
        }

        (int X, int Y) Point(double x, double y)
        {
            return (ToCoordinate(x * scaleX), ToCoordinate(y * scaleY));
        }
    }

    private static bool TryWriteFormulas(
        OfficeArtPropertyWriter target,
        CustomGeometry geometry,
        EvaluatedGeometry evaluated,
        Length width,
        Length height,
        long spaceWidth,
        long spaceHeight,
        Outline outline)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (GeometryPath path in geometry.Paths)
        {
            foreach (PathCommand command in path.Commands)
            {
                switch (command)
                {
                    case MoveToCommand move:
                        AddNames(names, move.Point);
                        break;
                    case LineToCommand line:
                        AddNames(names, line.Point);
                        break;
                    case CubicBezierToCommand curve:
                        AddNames(names, curve.Control1);
                        AddNames(names, curve.Control2);
                        AddNames(names, curve.End);
                        break;
                    case CloseCommand:
                        break;
                    default:
                        return false;
                }
            }
        }

        if (names.Count is 0 or > GuideFormulaConverter.MaxBinaryGuides || !TryGetAdjusts(geometry, out int[] adjusts) || FindGuides(geometry, names) is not { } guides
            || !GuideFormulaConverter.TryToBinary(geometry.AdjustValues, guides, out List<BinaryGuide>? formulas, out Dictionary<string, int>? indexes)
            || formulas.Count > GuideFormulaConverter.MaxBinaryGuides)
        {
            return false;
        }

        var context = new GuideContext(0, 0, (int)spaceWidth, (int)spaceHeight) { Adjusts = adjusts, ShapeWidth = width.Emu, ShapeHeight = height.Emu };
        double[] values = GuideFormulaConverter.Evaluate(formulas.ToArray(), context);
        var positions = new Dictionary<string, int>(names.Count, StringComparer.Ordinal);
        foreach (string name in names)
        {
            double wanted = evaluated.GetGuide(name);
            if (!(indexes.TryGetValue(name, out int index) || indexes.TryGetValue(DirectPrefix + name, out index)) || !(Math.Abs(values[index] - wanted) <= Math.Max(1, Math.Abs(wanted) * 1e-6)))
            {
                return false;
            }

            positions.Add(name, index);
        }

        foreach (GeometryPath path in geometry.Paths)
        {
            foreach (PathCommand command in path.Commands)
            {
                switch (command)
                {
                    case MoveToCommand move:
                        outline.Move(Point(move.Point));
                        break;
                    case LineToCommand line:
                        outline.Line(Point(line.Point));
                        break;
                    case CubicBezierToCommand curve:
                        outline.Curve(Point(curve.Control1), Point(curve.Control2), Point(curve.End));
                        break;
                    default:
                        outline.Close();
                        break;
                }
            }

            outline.End(path.Fill == PathFillMode.None, !path.Stroke);
        }

        byte[] bytes = new byte[formulas.Count * BinaryGuide.Size];
        for (int i = 0; i < formulas.Count; i++)
        {
            formulas[i].Write(bytes.AsSpan(i * BinaryGuide.Size));
        }

        target.SetArray(PropertyIds.Guides, BinaryGuide.Size, bytes);
        WriteAdjusts(target, Array.ConvertAll<int, int?>(adjusts, static value => value));
        return true;

        (int X, int Y) Point(GeometryPoint point)
        {
            return (Coordinate(point.X), Coordinate(point.Y));
        }

        // Values from 0x80000000 refer to the formulas.
        int Coordinate(GeometryValue value)
        {
            return value.GuideName is { } name ? int.MinValue + positions[name] : ToCoordinate(value.Literal);
        }
    }

    private static void AddNames(HashSet<string> names, GeometryPoint point)
    {
        AddName(names, point.X);
        AddName(names, point.Y);
    }

    private static void AddName(HashSet<string> names, GeometryValue? value)
    {
        if (value is { GuideName: { } name })
        {
            _ = names.Add(name);
        }
    }

    // The format has eight adjust values, all of them numbers.
    private static bool TryGetAdjusts(CustomGeometry geometry, out int[] values)
    {
        values = new int[geometry.AdjustValues.Count];
        if (values.Length > 8)
        {
            return false;
        }

        for (int i = 0; i < values.Length; i++)
        {
            GuideFormula formula = geometry.AdjustValues[i].Formula;
            if (formula.Operator != GuideOperator.Value || formula.A is not { IsLiteral: true, Literal: >= int.MinValue and <= int.MaxValue })
            {
                return false;
            }

            values[i] = (int)formula.A.Literal;
        }

        return true;
    }

    // The guides that the names need, in their order. A point that names an adjust value or a built-in guide gets a guide of its own.
    private static List<GeometryGuide>? FindGuides(CustomGeometry geometry, HashSet<string> names)
    {
        var defined = new HashSet<string>(StringComparer.Ordinal);
        foreach (GeometryGuide guide in geometry.Guides)
        {
            if (!defined.Add(guide.Name))
            {
                return null;
            }
        }

        foreach (GeometryGuide adjust in geometry.AdjustValues)
        {
            if (defined.Contains(adjust.Name))
            {
                return null;
            }
        }

        var needed = new HashSet<string>(names, StringComparer.Ordinal);
        var result = new List<GeometryGuide>();
        for (int i = geometry.Guides.Count - 1; i >= 0; i--)
        {
            GeometryGuide guide = geometry.Guides[i];
            if (needed.Contains(guide.Name))
            {
                AddName(needed, guide.Formula.A);
                AddName(needed, guide.Formula.B);
                AddName(needed, guide.Formula.C);
                result.Add(guide);
            }
        }

        result.Reverse();
        foreach (string name in names)
        {
            if (!defined.Contains(name))
            {
                result.Add(new GeometryGuide(DirectPrefix + name, new GuideFormula(GuideOperator.Value, GeometryValue.Guide(name))));
            }
        }

        return result;
    }

    private static void WriteSites(OfficeArtPropertyWriter target, EvaluatedGeometry geometry, double scaleX, double scaleY)
    {
        IReadOnlyList<EvaluatedConnectionSite> sites = geometry.ConnectionSites;
        int count = Math.Min(sites.Count, MaxElements);
        target.Set(PropertyIds.ConnectionSiteKind, count == 0 ? 0u : 2u);
        if (count == 0)
        {
            return;
        }

        var points = new List<(int X, int Y)>(count);
        byte[] directions = new byte[count * sizeof(int)];
        for (int i = 0; i < count; i++)
        {
            points.Add((ToCoordinate(sites[i].X * scaleX), ToCoordinate(sites[i].Y * scaleY)));
            BinaryPrimitives.WriteInt32LittleEndian(directions.AsSpan(i * sizeof(int)), ToCoordinate(sites[i].Direction * 180 / Math.PI * 65536));
        }

        target.SetArray(PropertyIds.ConnectionSites, PointSize, ToBytes(points));
        target.SetArray(PropertyIds.ConnectionSiteDirections, sizeof(int), directions);
    }

    private static void WriteTextRectangle(OfficeArtPropertyWriter target, EvaluatedRect rect, double scaleX, double scaleY, long width, long height)
    {
        ReadOnlySpan<int> edges = [ToCoordinate(rect.Left * scaleX), ToCoordinate(rect.Top * scaleY), ToCoordinate(rect.Right * scaleX), ToCoordinate(rect.Bottom * scaleY)];
        if (edges[0] == 0 && edges[1] == 0 && edges[2] == width && edges[3] == height)
        {
            return;
        }

        byte[] bytes = new byte[edges.Length * sizeof(int)];
        for (int i = 0; i < edges.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * sizeof(int)), edges[i]);
        }

        target.SetArray(PropertyIds.TextRectangles, bytes.Length, bytes);
    }

    // The vertices and the segments that say what they are ([MS-ODRAW] 2.2.52).
    private sealed class Outline
    {
        private int _first;

        internal List<(int X, int Y)> Points { get; } = [];

        internal List<ushort> Segments { get; } = [];

        internal void Move((int X, int Y) point)
        {
            Points.Add(point);
            Segments.Add(MoveSegment);
        }

        internal void Line((int X, int Y) point)
        {
            Points.Add(point);
            Extend(0);
        }

        internal void Curve((int X, int Y) control1, (int X, int Y) control2, (int X, int Y) end)
        {
            Points.Add(control1);
            Points.Add(control2);
            Points.Add(end);
            Extend(CurveSegment);
        }

        internal void Close()
        {
            Segments.Add(CloseSegment);
        }

        internal void End(bool hasNoFill, bool hasNoLine)
        {
            if (Segments.Count == _first)
            {
                return;
            }

            if (hasNoFill)
            {
                Segments.Add(NoFillSegment);
            }

            if (hasNoLine)
            {
                Segments.Add(NoLineSegment);
            }

            Segments.Add(EndSegment);
            _first = Segments.Count;
        }

        // Lines or curves that follow each other are one segment with their number.
        private void Extend(ushort kind)
        {
            if (Segments.Count > _first && (Segments[^1] & 0xE000) == kind && (Segments[^1] & MaxSegmentCount) is > 0 and < MaxSegmentCount)
            {
                Segments[^1]++;
                return;
            }

            Segments.Add((ushort)(kind | 1));
        }
    }
}
