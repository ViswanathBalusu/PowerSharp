// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Reuse;

/// <summary>A rectangle in the space of a sub-list, in points; <see cref="IsEmpty"/> when the sub-list paints nothing.</summary>
/// <param name="MinX">The left edge.</param>
/// <param name="MinY">The top edge.</param>
/// <param name="MaxX">The right edge.</param>
/// <param name="MaxY">The bottom edge.</param>
internal readonly record struct SubListBox(double MinX, double MinY, double MaxX, double MaxY)
{
    /// <summary>Gets the box of a sub-list that paints nothing.</summary>
    public static SubListBox Empty { get; } = new(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);

    /// <summary>Gets the box that stands for content whose extent is not known: a square of <see cref="SubListBounds.Limit"/> points around the origin.</summary>
    public static SubListBox Unbounded { get; } = new(-SubListBounds.Limit, -SubListBounds.Limit, SubListBounds.Limit, SubListBounds.Limit);

    /// <summary>Gets a value that tells whether the box holds no point.</summary>
    public bool IsEmpty => !(MinX <= MaxX && MinY <= MaxY);

    /// <summary>Gets the smallest box that holds both boxes.</summary>
    /// <param name="other">The other box.</param>
    /// <returns>The union.</returns>
    public SubListBox Union(SubListBox other)
    {
        if (IsEmpty)
        {
            return other;
        }

        return other.IsEmpty ? this : new SubListBox(Math.Min(MinX, other.MinX), Math.Min(MinY, other.MinY), Math.Max(MaxX, other.MaxX), Math.Max(MaxY, other.MaxY));
    }

    /// <summary>Gets the box that holds the image of this box under a matrix in the row-vector convention.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The bounds of the four transformed corners.</returns>
    public SubListBox Transform(Matrix3x2 matrix)
    {
        if (IsEmpty)
        {
            return this;
        }

        SubListBox result = Empty;
        for (int corner = 0; corner < 4; corner++)
        {
            double x = (corner & 1) == 0 ? MinX : MaxX;
            double y = (corner & 2) == 0 ? MinY : MaxY;
            double tx = (x * matrix.M11) + (y * matrix.M21) + matrix.M31;
            double ty = (x * matrix.M12) + (y * matrix.M22) + matrix.M32;
            result = result.Union(new SubListBox(tx, ty, tx, ty));
        }

        return result;
    }

    /// <summary>Gets the box grown by a distance on every side.</summary>
    /// <param name="distance">The distance, not negative.</param>
    /// <returns>The grown box, or this box when it is empty.</returns>
    public SubListBox Inflate(double distance)
    {
        return IsEmpty ? this : new SubListBox(MinX - distance, MinY - distance, MaxX + distance, MaxY + distance);
    }
}

/// <summary>
/// Computes the bounds of a sub-list in its own space for the <c>/BBox</c> of its Form XObject (spec 27 FR-PDF-131, section 6.4): the
/// union of what its commands can paint, without clips, so that the box does not depend on where the sub-list is drawn.
/// </summary>
/// <remarks>
/// <para>
/// The rules follow the builder's own bounds (spec 03 FR-DLS-016) without the clips: a fill is the tight bounds of its path under the
/// transform of its scope; a stroke is the same grown by half the width times the reach of the style (the miter limit for miter joins,
/// the square root of two for square caps, 1 otherwise) times the largest stretch of the transform, and a hairline by 1 point; an image is
/// the unit square under its matrix; a drawn sub-list is its own bounds under its matrix; a glyph run is the fill, and the stroke if it has one, of its outline. Layers with effects
/// have no bounds that this class can know, so a sub-list that has one gets <see cref="SubListBox.Unbounded"/> and its Form XObject is
/// never clipped. Links paint nothing.
/// </para>
/// <para>A box is clamped to ±<see cref="Limit"/> points, the real range of PDF 1.4.</para>
/// </remarks>
internal static class SubListBounds
{
    /// <summary>The largest coordinate of a box: 32,767 points, the largest real of PDF 1.4 (FR-PDF-043).</summary>
    public const double Limit = 32_767;

    // The reach of a square cap: the corner of the cap square lies this many half-widths from the end of the centerline.
    private const double SquareCapFactor = 1.4142135623730951;

    // A hairline is drawn one device pixel wide; one point is at least one device pixel at 72 DPI and above.
    private const double HairlineReach = 1.0;

    /// <summary>Computes the bounds of a sub-list.</summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <returns>The bounds clamped to ±<see cref="Limit"/>, <see cref="SubListBox.Empty"/> when nothing is painted, or <see cref="SubListBox.Unbounded"/> when the extent is not known.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static SubListBox Compute(DisplayList page, SubListId id)
    {
        ArgumentNullException.ThrowIfNull(page);
        Dictionary<SubListId, Measured> cache = [];
        Measured measured = Measure(page, id, cache, 0);
        return measured.Unbounded ? SubListBox.Unbounded : Clamp(measured.Box);
    }

    /// <summary>Computes the bounds of a run of commands in the space in which it starts, for the <c>/BBox</c> of a layer group (spec 27 FR-PDF-091): the rules of <see cref="Compute"/> applied to the commands from the first to the last, which must be balanced.</summary>
    /// <param name="page">The page that holds the resources the commands refer to.</param>
    /// <param name="commands">The commands, for example the content of a layer without its <c>PushLayer</c> and <c>PopLayer</c>.</param>
    /// <param name="payloads">The payloads of the commands.</param>
    /// <returns>The bounds clamped to ±<see cref="Limit"/>, <see cref="SubListBox.Empty"/> when nothing is painted, or <see cref="SubListBox.Unbounded"/> when the extent is not known.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static SubListBox ComputeRange(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        ArgumentNullException.ThrowIfNull(page);
        Measured measured = MeasureCommands(page, commands, payloads, [], 0);
        return measured.Unbounded ? SubListBox.Unbounded : Clamp(measured.Box);
    }

    private static SubListBox Clamp(SubListBox box)
    {
        return box.IsEmpty
            ? box
            : new SubListBox(Math.Max(box.MinX, -Limit), Math.Max(box.MinY, -Limit), Math.Min(box.MaxX, Limit), Math.Min(box.MaxY, Limit));
    }

    private static Measured Measure(DisplayList page, SubListId id, Dictionary<SubListId, Measured> cache, int depth)
    {
        if (cache.TryGetValue(id, out Measured known))
        {
            return known;
        }

        // The emitter refuses nesting beyond its limit; a chain this deep only reaches here from a damaged list.
        if (depth > PdfPageEmitter.MaxSubListDepth)
        {
            return new Measured(SubListBox.Empty, true);
        }

        SubList subList = page.Resources.SubLists[id];
        Measured result = MeasureCommands(page, subList.Commands, subList.Payloads, cache, depth);
        cache[id] = result;
        return result;
    }

    private static Measured MeasureCommands(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, Dictionary<SubListId, Measured> cache, int depth)
    {
        Stack<Matrix3x2> saved = new();
        Matrix3x2 current = Matrix3x2.Identity;
        SubListBox box = SubListBox.Empty;
        bool unbounded = false;
        for (int index = 0; index < commands.Length && !unbounded; index++)
        {
            Command command = commands[index];
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    saved.Push(current);
                    current = Matrix3x2.Multiply(command.AsPushTransform(payloads).Transform, current);
                    break;
                case Opcode.PopTransform:
                    if (saved.Count > 0)
                    {
                        current = saved.Pop();
                    }

                    break;
                case Opcode.FillPath:
                    box = box.Union(OfPath(page.Resources[command.AsFillPath().Path], current));
                    break;
                case Opcode.StrokePath:
                    {
                        StrokePathView stroke = command.AsStrokePath();
                        box = box.Union(OfStroke(page.Resources[stroke.Path], page.Resources[stroke.Stroke], current));
                        break;
                    }

                case Opcode.DrawImage:
                    box = box.Union(new SubListBox(0, 0, 1, 1).Transform(Matrix3x2.Multiply(command.AsDrawImage(payloads).Transform, current)));
                    break;
                case Opcode.DrawList:
                    {
                        DrawListView draw = command.AsDrawList(payloads);
                        Measured nested = Measure(page, draw.SubList, cache, depth + 1);
                        unbounded = nested.Unbounded;
                        box = box.Union(nested.Box.Transform(Matrix3x2.Multiply(draw.Transform, current)));
                        break;
                    }

                case Opcode.DrawGlyphRun:
                    {
                        DrawGlyphRunView text = command.AsDrawGlyphRun(payloads);
                        if (page.Resources[text.GlyphRun] is not GlyphRun run)
                        {
                            unbounded = true;
                            break;
                        }

                        Path outline = GlyphRunGeometry.GetOutline(run);
                        box = box.Union(text.Stroke is { } line ? OfStroke(outline, page.Resources[line], current) : OfPath(outline, current));
                        break;
                    }

                case Opcode.PushLayer:
                    unbounded = command.AsPushLayer(payloads).Parameters.Effects is { IsEmpty: false };
                    break;
                default:
                    break;
            }
        }

        if (!unbounded && !IsFinite(box))
        {
            unbounded = true;
        }

        return new Measured(box, unbounded);
    }

    private static bool IsFinite(SubListBox box)
    {
        return box.IsEmpty || (double.IsFinite(box.MinX) && double.IsFinite(box.MinY) && double.IsFinite(box.MaxX) && double.IsFinite(box.MaxY));
    }

    private static SubListBox OfPath(Path path, Matrix3x2 transform)
    {
        if (path.IsEmpty)
        {
            return SubListBox.Empty;
        }

        RectangleF bounds = PathBounds.Compute(path, transform);
        return new SubListBox(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    private static SubListBox OfStroke(Path path, StrokeStyle stroke, Matrix3x2 transform)
    {
        SubListBox box = OfPath(path, transform);
        return stroke.IsHairline ? box.Inflate(HairlineReach) : box.Inflate(StrokeReach(stroke) * LargestStretch(transform));
    }

    // How far the outline of a stroke reaches from the centerline, in the space of the stroke.
    private static double StrokeReach(StrokeStyle stroke)
    {
        double factor = stroke.Join == StrokeJoin.Miter ? stroke.MiterLimit : 1.0;
        if (stroke.Cap == StrokeCap.Square && factor < SquareCapFactor)
        {
            factor = SquareCapFactor;
        }

        return stroke.Width * 0.5 * factor;
    }

    // The larger singular value of the linear part: sigma^2 = (S + sqrt(S^2 - 4 D^2)) / 2 with S the sum of the squared entries and D the determinant.
    private static double LargestStretch(Matrix3x2 transform)
    {
        double a = transform.M11;
        double b = transform.M12;
        double c = transform.M21;
        double d = transform.M22;
        double sum = (a * a) + (b * b) + (c * c) + (d * d);
        double determinant = (a * d) - (b * c);
        double discriminant = (sum * sum) - (4.0 * determinant * determinant);
        double root = discriminant > 0.0 ? Math.Sqrt(discriminant) : 0.0;
        return Math.Sqrt((sum + root) * 0.5);
    }

    private readonly record struct Measured(SubListBox Box, bool Unbounded);
}
