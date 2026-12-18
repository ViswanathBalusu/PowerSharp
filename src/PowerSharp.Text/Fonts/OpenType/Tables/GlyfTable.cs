// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>The header of a glyph in <c>glyf</c>: the number of contours and the bounding box that the font states.</summary>
/// <param name="ContourCount">The number of contours of a simple glyph (0 for a glyph without contours), or a negative number for a composite glyph.</param>
/// <param name="XMin">The smallest x of the points of the glyph, as the font states it.</param>
/// <param name="YMin">The smallest y of the points of the glyph, as the font states it.</param>
/// <param name="XMax">The largest x of the points of the glyph, as the font states it.</param>
/// <param name="YMax">The largest y of the points of the glyph, as the font states it.</param>
internal readonly record struct GlyfGlyphHeader(int ContourCount, short XMin, short YMin, short XMax, short YMax)
{
    /// <summary>Gets a value indicating whether the glyph is a composite of other glyphs.</summary>
    public bool IsComposite => ContourCount < 0;
}

/// <summary>The net deltas of the phantom points of a glyph at a variation instance, in font units (OpenType 1.9.1, "gvar", "Phantom points").</summary>
/// <param name="LeftX">The x delta of the left side bearing point (the first phantom point).</param>
/// <param name="AdvanceX">The x delta of the advance width point (the second).</param>
/// <param name="TopY">The y delta of the top origin point (the third).</param>
/// <param name="BottomY">The y delta of the advance height point (the fourth).</param>
internal readonly record struct PhantomDeltas(double LeftX, double AdvanceX, double TopY, double BottomY);

/// <summary>A glyph of <c>glyf</c> at a variation instance: its outline, the control box of its points and the deltas of its phantom points.</summary>
/// <param name="Outline">The outline in font units.</param>
/// <param name="ControlBox">The smallest rectangle around every point of the outline, on- and off-curve; the default rectangle without points.</param>
/// <param name="HasPoints"><see langword="true"/> when the outline has points.</param>
/// <param name="Phantoms">The deltas of the phantom points of the glyph whose metrics apply (<see cref="GlyfTable.GetMetricsGlyphId"/>).</param>
internal readonly record struct VariedGlyph(GlyphOutline Outline, RectangleF ControlBox, bool HasPoints, PhantomDeltas Phantoms);

/// <summary>
/// The glyph data table <c>glyf</c> with the index <see cref="LocaTable"/> (OpenType 1.9.1, "glyf"; chapter 12 section 4.1 and 8.2,
/// FR-LYT-012, FR-LYT-023): TrueType outlines as quadratic curves, simple glyphs from flagged points and composite glyphs from
/// transformed components.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="GetOutline"/> returns the outline in font units, y up, as a <see cref="GlyphOutline"/>. A simple glyph is a list of
/// contours of on-curve and off-curve points; two off-curve points in a row imply an on-curve point at their midpoint, and a contour
/// whose first point is off-curve starts at the last point when that is on-curve and at the midpoint of the first and the last
/// otherwise. A contour of one point (an anchor of point matching) draws nothing. A composite glyph is flattened: every component
/// is loaded, transformed (scale, x and y scale or 2 by 2 matrix in F2DOT14) and moved by its offset, which is given either as x and
/// y values (scaled or not, by the component flags) or by matching a point of the glyph so far to a point of the component. Hinting
/// instructions, the rounding of offsets to the pixel grid and the overlap flags do not change an outline in font units and are
/// ignored. <see cref="GetMetricsGlyphId"/> follows <c>USE_MY_METRICS</c>.
/// </para>
/// <para>
/// <see cref="GetVariedGlyph"/> loads a glyph of a variable font at an instance (chapter 12 FR-LYT-332): the <c>gvar</c> deltas of every
/// simple glyph, inferred for the points a tuple does not list, move its points before they are placed, and those of a composite glyph
/// move the offsets of its components given as x and y values (before a scaled offset is scaled; components placed by point matching
/// ignore them), the most deeply nested glyphs first. Transforms do not vary. The deltas stay fractions in the outline.
/// </para>
/// <para>
/// Every read is bounds-checked and every count is bounded before anything is allocated from it (chapter 12 sections 6.1.1 and 8.2,
/// FR-LYT-430): a glyph has at most 65,536 points; composite nesting is limited to <see cref="MaxCompositeDepth"/>
/// (<c>Font.MaxCompositeDepth</c>) and a glyph that refers to itself through its components is rejected; one top-level glyph loads at
/// most <see cref="MaxCompositeComponents"/> components (<c>Font.MaxCompositeComponents</c>) and <see cref="MaxOutlinePoints"/>
/// points in all, so that a tree of components cannot multiply work or memory. The values of <c>maxp</c> are not trusted.
/// </para>
/// <para>
/// A fault never throws (FR-LYT-024, FR-LYT-031). A broken glyph, which is one that is truncated, has contour ends that do not
/// increase or exceeds the budget, has the empty outline (PS1202). A component that cannot be loaded (a glyph ID beyond the glyph
/// count, a recursive or too deep reference, a broken glyph) is left out and the rest of the composite is kept; a component record that
/// is cut off ends the list of components. The table is immutable and thread-safe; <see cref="GetOutline"/> keeps its state in locals.
/// </para>
/// </remarks>
internal sealed class GlyfTable
{
    /// <summary>The deepest nesting of composite glyphs: <c>Font.MaxCompositeDepth</c> (chapter 12 section 8.2).</summary>
    public const int MaxCompositeDepth = TextLimits.MaxCompositeDepth;

    /// <summary>The most components that one top-level glyph loads, counted over its whole tree: <c>Font.MaxCompositeComponents</c> (chapter 12 section 8.2).</summary>
    public const int MaxCompositeComponents = TextLimits.MaxCompositeComponents;

    /// <summary>The most points that one top-level glyph holds after flattening; four times the 65,536 points of one simple glyph.</summary>
    public const int MaxOutlinePoints = 262_144;

    /// <summary>The length of the header of a glyph: <c>numberOfContours</c> and the bounding box.</summary>
    public const int HeaderLength = 10;

    private const int FlagOnCurve = 0x01;
    private const int FlagXShort = 0x02;
    private const int FlagYShort = 0x04;
    private const int FlagRepeat = 0x08;
    private const int FlagXSameOrPositive = 0x10;
    private const int FlagYSameOrPositive = 0x20;

    private const int ComponentArgsAreWords = 0x0001;
    private const int ComponentArgsAreXY = 0x0002;
    private const int ComponentHaveScale = 0x0008;
    private const int ComponentMoreComponents = 0x0020;
    private const int ComponentHaveXYScale = 0x0040;
    private const int ComponentHaveTwoByTwo = 0x0080;
    private const int ComponentUseMyMetrics = 0x0200;
    private const int ComponentScaledOffset = 0x0800;
    private const int ComponentUnscaledOffset = 0x1000;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly LocaTable _loca;
    private readonly TableDiagnostics _diagnostics;

    private GlyfTable(ReadOnlyMemory<byte> data, LocaTable loca, in TableDiagnostics diagnostics)
    {
        _data = data;
        _loca = loca;
        _diagnostics = diagnostics;
    }

    private enum GlyphStatus
    {
        Loaded,
        Broken,
        OverBudget,
    }

    /// <summary>Gets the number of glyphs: <c>maxp.numGlyphs</c>.</summary>
    public int GlyphCount => _loca.GlyphCount;

    /// <summary>Reads the <c>glyf</c> and <c>loca</c> tables of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="head">The font header, which gives the format of <c>loca</c>.</param>
    /// <param name="maxp">The maximum profile, which gives the glyph count.</param>
    /// <returns>The table, or <see langword="null"/> when the face lacks <c>glyf</c> or <c>loca</c>.</returns>
    public static GlyfTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, HeadTable head, MaxpTable maxp)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(maxp);
        if (!TableDiagnostics.TryOpen(directory, SfntTag.Glyf, reporter, out ReadOnlyMemory<byte> glyf, out TableDiagnostics diagnostics))
        {
            return null;
        }

        var loca = LocaTable.Load(directory, reporter, head, maxp.GlyphCount, glyf.Length);
        return loca is null ? null : new GlyfTable(glyf, loca, diagnostics);
    }

    /// <summary>Makes the table from its parts.</summary>
    /// <param name="glyf">The bytes of the <c>glyf</c> table; the table keeps them.</param>
    /// <param name="loca">The index, made for a <c>glyf</c> table of this length.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table.</returns>
    public static GlyfTable Parse(ReadOnlyMemory<byte> glyf, LocaTable loca, in TableDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(loca);
        return new GlyfTable(glyf, loca, diagnostics);
    }

    /// <summary>Reads the header of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="header">The header.</param>
    /// <returns><see langword="true"/> when the glyph has data with a complete header; <see langword="false"/> for an empty glyph, a truncated header and a glyph ID outside the font.</returns>
    public bool TryGetHeader(int glyphId, out GlyfGlyphHeader header)
    {
        if (!TryGetGlyphData(glyphId, out ReadOnlySpan<byte> data) || data.Length < HeaderLength)
        {
            header = default;
            return false;
        }

        header = new GlyfGlyphHeader(
            BinaryPrimitives.ReadInt16BigEndian(data),
            BinaryPrimitives.ReadInt16BigEndian(data.Slice(2)),
            BinaryPrimitives.ReadInt16BigEndian(data.Slice(4)),
            BinaryPrimitives.ReadInt16BigEndian(data.Slice(6)),
            BinaryPrimitives.ReadInt16BigEndian(data.Slice(8)));
        return true;
    }

    /// <summary>
    /// Finds the glyph whose metrics a glyph uses: the glyph itself, or for a composite glyph the component that has the
    /// <c>USE_MY_METRICS</c> flag (the first one when several have it), followed through nested composites.
    /// </summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The glyph ID whose advance and side bearing apply; <paramref name="glyphId"/> when no component claims the metrics.</returns>
    public int GetMetricsGlyphId(int glyphId)
    {
        int current = glyphId;
        for (int depth = 0; depth < MaxCompositeDepth; depth++)
        {
            if (!TryGetGlyphData(current, out ReadOnlySpan<byte> data) || data.Length < HeaderLength || BinaryPrimitives.ReadInt16BigEndian(data) >= 0)
            {
                return current;
            }

            var reader = new FontDataReader(data);
            reader.Skip(HeaderLength);
            int next = -1;
            for (int n = 0; n < MaxCompositeComponents && TryReadComponent(ref reader, out Component component); n++)
            {
                if ((component.Flags & ComponentUseMyMetrics) != 0 && component.GlyphId < GlyphCount)
                {
                    next = component.GlyphId;
                    break;
                }

                if ((component.Flags & ComponentMoreComponents) == 0)
                {
                    break;
                }
            }

            if (next < 0)
            {
                return current;
            }

            current = next;
        }

        return current;
    }

    /// <summary>Gets the outline of a glyph in font units.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The outline; the empty outline for an empty glyph, a glyph ID outside the font and a glyph that is broken (PS1202).</returns>
    public GlyphOutline GetOutline(int glyphId)
    {
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return GlyphOutline.Empty;
        }

        var buffer = new OutlineBuffer();
        GlyphStatus status = LoadGlyph(glyphId, buffer);
        if (status == GlyphStatus.OverBudget)
        {
            Fault(glyphId, "the glyph needs more components or points than Font.MaxCompositeComponents and the point limit allow, and is empty.");
            return GlyphOutline.Empty;
        }

        return status == GlyphStatus.Loaded && buffer.ContourCount != 0 ? BuildOutline(buffer) : GlyphOutline.Empty;
    }

    /// <summary>Gets a glyph at a variation instance: its outline with the <c>gvar</c> deltas applied, its control box and the deltas of its phantom points.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="gvar">The glyph variations of the face.</param>
    /// <param name="coordinates">The normalized coordinates of the instance in <c>F2DOT14</c> units.</param>
    /// <returns>The glyph; the empty outline without points for an empty glyph, a glyph ID outside the font and a broken glyph (PS1202).</returns>
    public VariedGlyph GetVariedGlyph(int glyphId, GvarTable gvar, ReadOnlySpan<int> coordinates)
    {
        ArgumentNullException.ThrowIfNull(gvar);
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return new VariedGlyph(GlyphOutline.Empty, default, false, default);
        }

        var buffer = new OutlineBuffer
        {
            Gvar = gvar,
            Coordinates = coordinates.ToArray(),
            MetricsGlyph = GetMetricsGlyphId(glyphId),
        };
        GlyphStatus status = LoadGlyph(glyphId, buffer);
        if (status == GlyphStatus.OverBudget)
        {
            Fault(glyphId, "the glyph needs more components or points than Font.MaxCompositeComponents and the point limit allow, and is empty.");
            return new VariedGlyph(GlyphOutline.Empty, default, false, buffer.Phantoms);
        }

        if (status != GlyphStatus.Loaded || buffer.ContourCount == 0 || buffer.Count == 0)
        {
            return new VariedGlyph(GlyphOutline.Empty, default, false, buffer.Phantoms);
        }

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        for (int i = 0; i < buffer.Count; i++)
        {
            minX = Math.Min(minX, buffer.X[i]);
            minY = Math.Min(minY, buffer.Y[i]);
            maxX = Math.Max(maxX, buffer.X[i]);
            maxY = Math.Max(maxY, buffer.Y[i]);
        }

        return new VariedGlyph(BuildOutline(buffer), RectangleF.FromEdges(minX, minY, maxX, maxY), true, buffer.Phantoms);
    }

    // F2DOT14 to a number.
    private static double F2Dot14(short raw)
    {
        return raw / 16384.0;
    }

    private static bool TryReadComponent(ref FontDataReader reader, out Component component)
    {
        component = default;
        if (reader.Remaining < 4)
        {
            return false;
        }

        int flags = reader.ReadUInt16();
        int glyphId = reader.ReadUInt16();
        int argBytes = (flags & ComponentArgsAreWords) != 0 ? 4 : 2;
        int transformBytes = (flags & ComponentHaveScale) != 0 ? 2 : (flags & ComponentHaveXYScale) != 0 ? 4 : (flags & ComponentHaveTwoByTwo) != 0 ? 8 : 0;
        if (reader.Remaining < argBytes + transformBytes)
        {
            return false;
        }

        bool xy = (flags & ComponentArgsAreXY) != 0;
        int arg1;
        int arg2;
        if ((flags & ComponentArgsAreWords) != 0)
        {
            arg1 = xy ? reader.ReadInt16() : reader.ReadUInt16();
            arg2 = xy ? reader.ReadInt16() : reader.ReadUInt16();
        }
        else
        {
            arg1 = xy ? reader.ReadSByte() : reader.ReadByte();
            arg2 = xy ? reader.ReadSByte() : reader.ReadByte();
        }

        double a = 1.0;
        double b = 0.0;
        double c = 0.0;
        double d = 1.0;
        if ((flags & ComponentHaveScale) != 0)
        {
            a = F2Dot14(reader.ReadInt16());
            d = a;
        }
        else if ((flags & ComponentHaveXYScale) != 0)
        {
            a = F2Dot14(reader.ReadInt16());
            d = F2Dot14(reader.ReadInt16());
        }
        else if ((flags & ComponentHaveTwoByTwo) != 0)
        {
            a = F2Dot14(reader.ReadInt16());
            b = F2Dot14(reader.ReadInt16());
            c = F2Dot14(reader.ReadInt16());
            d = F2Dot14(reader.ReadInt16());
        }

        component = new Component(flags, glyphId, arg1, arg2, a, b, c, d);
        return true;
    }

    private bool TryGetGlyphData(int glyphId, out ReadOnlySpan<byte> data)
    {
        if (_loca.TryGetRange(glyphId, out int offset, out int length) && length > 0 && (long)offset + length <= _data.Length)
        {
            data = _data.Span.Slice(offset, length);
            return true;
        }

        data = default;
        return false;
    }

    private void Fault(int glyphId, string text)
    {
        _loca.TryGetRange(glyphId, out int offset, out _);
        _diagnostics.Fault(offset, string.Create(CultureInfo.InvariantCulture, $"Glyph {glyphId}: {text}"));
    }

    private GlyphStatus LoadGlyph(int glyphId, OutlineBuffer buffer)
    {
        if (!_loca.TryGetRange(glyphId, out int offset, out int length))
        {
            return GlyphStatus.Broken;
        }

        if (length == 0)
        {
            VaryPhantomsOnly(glyphId, buffer);
            return GlyphStatus.Loaded;
        }

        if (length < HeaderLength || (long)offset + length > _data.Length)
        {
            Fault(glyphId, "the glyph data is shorter than its header, and the glyph is empty.");
            return GlyphStatus.Broken;
        }

        ReadOnlySpan<byte> data = _data.Span.Slice(offset, length);
        int contourCount = BinaryPrimitives.ReadInt16BigEndian(data);
        if (contourCount == 0)
        {
            VaryPhantomsOnly(glyphId, buffer);
            return GlyphStatus.Loaded;
        }

        return contourCount > 0
            ? LoadSimple(glyphId, data, contourCount, buffer)
            : LoadComposite(glyphId, data, buffer);
    }

    private GlyphStatus LoadSimple(int glyphId, ReadOnlySpan<byte> data, int contourCount, OutlineBuffer buffer)
    {
        var reader = new FontDataReader(data);
        reader.Skip(HeaderLength);
        if (!reader.CheckCount(contourCount, 2))
        {
            Fault(glyphId, "the contour end points do not fit in the glyph data, and the glyph is empty.");
            return GlyphStatus.Broken;
        }

        int baseCount = buffer.Count;
        buffer.EnsureContours(buffer.ContourCount + contourCount);
        int previousEnd = -1;
        for (int i = 0; i < contourCount; i++)
        {
            int end = reader.ReadUInt16();
            if (end <= previousEnd)
            {
                Fault(glyphId, "the contour end points do not increase, and the glyph is empty.");
                return GlyphStatus.Broken;
            }

            buffer.Ends[buffer.ContourCount + i] = baseCount + end;
            previousEnd = end;
        }

        int pointCount = previousEnd + 1;
        if (baseCount + pointCount > MaxOutlinePoints)
        {
            return GlyphStatus.OverBudget;
        }

        int instructionLength = reader.ReadUInt16();
        reader.Skip(instructionLength);
        byte[] flags = buffer.GetFlagScratch(pointCount);
        bool repeatClamped = false;
        for (int i = 0; i < pointCount && !reader.IsFaulted;)
        {
            byte flag = reader.ReadByte();
            flags[i++] = flag;
            if ((flag & FlagRepeat) != 0)
            {
                int repeat = reader.ReadByte();
                if (repeat > pointCount - i)
                {
                    repeat = pointCount - i;
                    repeatClamped = true;
                }

                flags.AsSpan(i, repeat).Fill(flag);
                i += repeat;
            }
        }

        if (reader.IsFaulted)
        {
            // The flags did not fit: nothing is allocated for the points that the end points claimed.
            Fault(glyphId, "the glyph data is cut off before its flags end, and the glyph is empty.");
            return GlyphStatus.Broken;
        }

        buffer.EnsurePoints(baseCount + pointCount);
        long x = 0;
        for (int i = 0; i < pointCount && !reader.IsFaulted; i++)
        {
            int flag = flags[i];
            if ((flag & FlagXShort) != 0)
            {
                int delta = reader.ReadByte();
                x += (flag & FlagXSameOrPositive) != 0 ? delta : -delta;
            }
            else if ((flag & FlagXSameOrPositive) == 0)
            {
                x += reader.ReadInt16();
            }

            buffer.X[baseCount + i] = x;
            buffer.OnCurve[baseCount + i] = (flag & FlagOnCurve) != 0;
        }

        long y = 0;
        for (int i = 0; i < pointCount && !reader.IsFaulted; i++)
        {
            int flag = flags[i];
            if ((flag & FlagYShort) != 0)
            {
                int delta = reader.ReadByte();
                y += (flag & FlagYSameOrPositive) != 0 ? delta : -delta;
            }
            else if ((flag & FlagYSameOrPositive) == 0)
            {
                y += reader.ReadInt16();
            }

            buffer.Y[baseCount + i] = y;
        }

        if (reader.IsFaulted)
        {
            Fault(glyphId, "the glyph data is cut off before its flags or coordinates end, and the glyph is empty.");
            return GlyphStatus.Broken;
        }

        if (repeatClamped)
        {
            Fault(glyphId, "a flag repeat runs past the last point and is cut to the number of points.");
        }

        if (buffer.Gvar is not null)
        {
            VarySimple(glyphId, buffer, baseCount, pointCount, contourCount);
        }

        buffer.Count = baseCount + pointCount;
        buffer.ContourCount += contourCount;
        return GlyphStatus.Loaded;
    }

    private GlyphStatus LoadComposite(int glyphId, ReadOnlySpan<byte> data, OutlineBuffer buffer)
    {
        if (buffer.StackDepth >= MaxCompositeDepth)
        {
            Fault(glyphId, "the composite nesting exceeds Font.MaxCompositeDepth, and the glyph is left out.");
            return GlyphStatus.Broken;
        }

        for (int i = 0; i < buffer.StackDepth; i++)
        {
            if (buffer.Stack[i] == glyphId)
            {
                Fault(glyphId, "the glyph contains itself through its components, and the reference is left out.");
                return GlyphStatus.Broken;
            }
        }

        buffer.Stack[buffer.StackDepth++] = glyphId;
        GlyphStatus status = LoadComponents(glyphId, data, buffer);
        buffer.StackDepth--;
        return status;
    }

    private GlyphStatus LoadComponents(int glyphId, ReadOnlySpan<byte> data, OutlineBuffer buffer)
    {
        var reader = new FontDataReader(data);
        reader.Skip(HeaderLength);
        int baseCount = buffer.Count;
        int baseContours = buffer.ContourCount;
        (double[] OffsetX, double[] OffsetY)? deltas = buffer.Gvar is not null ? VaryComposite(glyphId, data, buffer) : null;
        int loaded = 0;
        while (true)
        {
            if (!TryReadComponent(ref reader, out Component component))
            {
                Fault(glyphId, loaded == 0 ? "the first component record is cut off, and the glyph is empty." : "a component record is cut off, and the components after it are left out.");
                break;
            }

            if (++buffer.ComponentsVisited > MaxCompositeComponents)
            {
                buffer.Truncate(baseCount, baseContours);
                return GlyphStatus.OverBudget;
            }

            int index = loaded++;
            int componentStart = buffer.Count;
            if ((uint)component.GlyphId >= (uint)GlyphCount)
            {
                Fault(glyphId, "a component refers to a glyph beyond the glyph count, and is left out.");
            }
            else
            {
                GlyphStatus status = LoadGlyph(component.GlyphId, buffer);
                if (status == GlyphStatus.OverBudget)
                {
                    buffer.Truncate(baseCount, baseContours);
                    return GlyphStatus.OverBudget;
                }

                if (status == GlyphStatus.Loaded && buffer.Count > componentStart)
                {
                    double deltaX = deltas is { } d && index < d.OffsetX.Length ? d.OffsetX[index] : 0;
                    double deltaY = deltas is { } e && index < e.OffsetY.Length ? e.OffsetY[index] : 0;
                    Place(glyphId, component, baseCount, componentStart, buffer, deltaX, deltaY);
                }
            }

            if ((component.Flags & ComponentMoreComponents) == 0)
            {
                break;
            }
        }

        return GlyphStatus.Loaded;
    }

    // Transforms the points of a component, which are the points from componentStart to the end, and moves them by the offset, which
    // the gvar deltas of the component (offsetDeltaX, offsetDeltaY) adjust before it is scaled when it is given as x and y values.
    private void Place(int glyphId, in Component component, int glyphStart, int componentStart, OutlineBuffer buffer, double offsetDeltaX, double offsetDeltaY)
    {
        int end = buffer.Count;
        bool transformed = (component.Flags & (ComponentHaveScale | ComponentHaveXYScale | ComponentHaveTwoByTwo)) != 0;
        if (transformed)
        {
            float[] xs = buffer.X;
            float[] ys = buffer.Y;
            for (int i = componentStart; i < end; i++)
            {
                double px = xs[i];
                double py = ys[i];
                xs[i] = (float)((component.A * px) + (component.C * py));
                ys[i] = (float)((component.B * px) + (component.D * py));
            }
        }

        double dx;
        double dy;
        if ((component.Flags & ComponentArgsAreXY) != 0)
        {
            dx = component.Arg1 + offsetDeltaX;
            dy = component.Arg2 + offsetDeltaY;
            if (transformed && (component.Flags & ComponentScaledOffset) != 0 && (component.Flags & ComponentUnscaledOffset) == 0)
            {
                // The offset is scaled by the lengths of the columns of the matrix.
                dx *= Math.Sqrt((component.A * component.A) + (component.C * component.C));
                dy *= Math.Sqrt((component.D * component.D) + (component.B * component.B));
            }
        }
        else
        {
            // Point matching: point Arg1 of the glyph so far lies on point Arg2 of the component (the points are numbered from the start of each).
            int parentPoint = glyphStart + component.Arg1;
            int componentPoint = componentStart + component.Arg2;
            if (parentPoint < componentStart && componentPoint < end)
            {
                dx = (double)buffer.X[parentPoint] - buffer.X[componentPoint];
                dy = (double)buffer.Y[parentPoint] - buffer.Y[componentPoint];
            }
            else
            {
                Fault(glyphId, "a component matches a point that does not exist, and is placed without an offset.");
                dx = 0.0;
                dy = 0.0;
            }
        }

        if (dx != 0.0 || dy != 0.0)
        {
            float[] xs = buffer.X;
            float[] ys = buffer.Y;
            for (int i = componentStart; i < end; i++)
            {
                xs[i] = (float)(xs[i] + dx);
                ys[i] = (float)(ys[i] + dy);
            }
        }
    }

    // The gvar deltas of a simple glyph: added to its points, which lie from baseCount on in glyph-local order; its contour ends are the
    // last contourCount entries of the buffer, not yet counted.
    private static void VarySimple(int glyphId, OutlineBuffer buffer, int baseCount, int pointCount, int contourCount)
    {
        GvarTable gvar = buffer.Gvar!;
        if (!gvar.HasVariations(glyphId))
        {
            return;
        }

        int total = pointCount + GvarTable.PhantomPointCount;
        float[] xs = new float[total];
        float[] ys = new float[total];
        Array.Copy(buffer.X, baseCount, xs, 0, pointCount);
        Array.Copy(buffer.Y, baseCount, ys, 0, pointCount);
        int[] ends = new int[contourCount];
        for (int i = 0; i < contourCount; i++)
        {
            ends[i] = buffer.Ends[buffer.ContourCount + i] - baseCount;
        }

        double[] deltaX = new double[total];
        double[] deltaY = new double[total];
        if (!gvar.TryGetDeltas(glyphId, buffer.Coordinates, xs, ys, ends, deltaX, deltaY))
        {
            return;
        }

        for (int i = 0; i < pointCount; i++)
        {
            buffer.X[baseCount + i] = (float)(xs[i] + deltaX[i]);
            buffer.Y[baseCount + i] = (float)(ys[i] + deltaY[i]);
        }

        KeepPhantoms(glyphId, buffer, deltaX, deltaY, pointCount);
    }

    // The gvar deltas of a composite glyph: one per component record, in the order of the records, then the phantom points.
    private static (double[] OffsetX, double[] OffsetY)? VaryComposite(int glyphId, ReadOnlySpan<byte> data, OutlineBuffer buffer)
    {
        GvarTable gvar = buffer.Gvar!;
        if (!gvar.HasVariations(glyphId))
        {
            return null;
        }

        var reader = new FontDataReader(data);
        reader.Skip(HeaderLength);
        int componentCount = 0;
        while (componentCount <= MaxCompositeComponents && TryReadComponent(ref reader, out Component component))
        {
            componentCount++;
            if ((component.Flags & ComponentMoreComponents) == 0)
            {
                break;
            }
        }

        int total = componentCount + GvarTable.PhantomPointCount;
        double[] deltaX = new double[total];
        double[] deltaY = new double[total];
        if (!gvar.TryGetDeltas(glyphId, buffer.Coordinates, [], [], [], deltaX, deltaY))
        {
            return null;
        }

        KeepPhantoms(glyphId, buffer, deltaX, deltaY, componentCount);
        return (deltaX, deltaY);
    }

    // A glyph without points still has phantom points, whose deltas give its metrics.
    private static void VaryPhantomsOnly(int glyphId, OutlineBuffer buffer)
    {
        if (buffer.Gvar is not { } gvar || glyphId != buffer.MetricsGlyph || buffer.PhantomsKept || !gvar.HasVariations(glyphId))
        {
            return;
        }

        double[] deltaX = new double[GvarTable.PhantomPointCount];
        double[] deltaY = new double[GvarTable.PhantomPointCount];
        if (gvar.TryGetDeltas(glyphId, buffer.Coordinates, [], [], [], deltaX, deltaY))
        {
            KeepPhantoms(glyphId, buffer, deltaX, deltaY, 0);
        }
    }

    // Keeps the phantom point deltas of the glyph whose metrics apply (the glyph itself or its USE_MY_METRICS component).
    private static void KeepPhantoms(int glyphId, OutlineBuffer buffer, double[] deltaX, double[] deltaY, int first)
    {
        if (glyphId == buffer.MetricsGlyph && !buffer.PhantomsKept)
        {
            buffer.Phantoms = new PhantomDeltas(deltaX[first], deltaX[first + 1], deltaY[first + 2], deltaY[first + 3]);
            buffer.PhantomsKept = true;
        }
    }

    private static GlyphOutline BuildOutline(OutlineBuffer buffer)
    {
        var builder = new PathBuilder();
        int first = 0;
        for (int contour = 0; contour < buffer.ContourCount; contour++)
        {
            int last = buffer.Ends[contour];
            AddContour(builder, buffer, first, last);
            first = last + 1;
        }

        var path = builder.ToPath();
        return path.IsEmpty ? GlyphOutline.Empty : new GlyphOutline(path);
    }

    // The contour of the points first to last (both included) as lines and quadratic curves.
    private static void AddContour(PathBuilder builder, OutlineBuffer buffer, int first, int last)
    {
        if (last <= first)
        {
            // A single point draws nothing.
            return;
        }

        float[] xs = buffer.X;
        float[] ys = buffer.Y;
        bool[] on = buffer.OnCurve;
        Vector2 start;
        int from = first;
        int to = last;
        if (on[first])
        {
            start = new Vector2(xs[first], ys[first]);
            from = first + 1;
        }
        else if (on[last])
        {
            start = new Vector2(xs[last], ys[last]);
            to = last - 1;
        }
        else
        {
            start = new Vector2((xs[first] + xs[last]) * 0.5f, (ys[first] + ys[last]) * 0.5f);
        }

        builder.MoveTo(start);
        bool hasControl = false;
        Vector2 control = default;
        for (int i = from; i <= to; i++)
        {
            var point = new Vector2(xs[i], ys[i]);
            if (on[i])
            {
                if (hasControl)
                {
                    builder.QuadTo(control, point);
                    hasControl = false;
                }
                else
                {
                    builder.LineTo(point);
                }
            }
            else
            {
                if (hasControl)
                {
                    builder.QuadTo(control, (control + point) * 0.5f);
                }

                control = point;
                hasControl = true;
            }
        }

        if (hasControl)
        {
            builder.QuadTo(control, start);
        }

        builder.Close();
    }

    private readonly record struct Component(int Flags, int GlyphId, int Arg1, int Arg2, double A, double B, double C, double D);

    // The points and contours of the glyph that is being loaded, in the order of the glyph and its components.
    private sealed class OutlineBuffer
    {
        private byte[] _flagScratch = [];

        public float[] X { get; private set; } = new float[64];

        public float[] Y { get; private set; } = new float[64];

        public bool[] OnCurve { get; private set; } = new bool[64];

        public int[] Ends { get; private set; } = new int[8];

        public int[] Stack { get; } = new int[MaxCompositeDepth];

        public int Count { get; set; }

        public int ContourCount { get; set; }

        public int StackDepth { get; set; }

        public int ComponentsVisited { get; set; }

        // The variation instance, when the glyph is loaded through GetVariedGlyph.
        public GvarTable? Gvar { get; init; }

        public int[] Coordinates { get; init; } = [];

        public int MetricsGlyph { get; init; } = -1;

        public PhantomDeltas Phantoms { get; set; }

        public bool PhantomsKept { get; set; }

        public void EnsurePoints(int needed)
        {
            if (needed > X.Length)
            {
                int size = Math.Max(needed, Math.Min(X.Length * 2, MaxOutlinePoints));
                X = Grow(X, size);
                Y = Grow(Y, size);
                OnCurve = Grow(OnCurve, size);
            }
        }

        public void EnsureContours(int needed)
        {
            if (needed > Ends.Length)
            {
                Ends = Grow(Ends, Math.Max(needed, Ends.Length * 2));
            }
        }

        public byte[] GetFlagScratch(int count)
        {
            if (_flagScratch.Length < count)
            {
                _flagScratch = new byte[count];
            }

            return _flagScratch;
        }

        public void Truncate(int count, int contourCount)
        {
            Count = count;
            ContourCount = contourCount;
        }

        private static T[] Grow<T>(T[] array, int size)
        {
            var grown = new T[size];
            Array.Copy(array, grown, array.Length);
            return grown;
        }
    }
}
