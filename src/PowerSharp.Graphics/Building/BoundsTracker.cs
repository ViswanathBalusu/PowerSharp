// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// Computes the conservative bounds of every command that a <see cref="DisplayListBuilder"/> records (spec 03 section 10.1,
/// FR-DLS-016): one rectangle per command, in the space of the builder (page space for a page, the space of the sub-list for a
/// sub-list), which backends use for culling and raster-island sizing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Conservative.</b> A bound is never smaller than the area the command can paint; it may be larger. The rules per command:
/// </para>
/// <list type="bullet">
/// <item><description><c>FillPath</c>: the tight bounds of the path under the current transform (<see cref="PathBounds.Compute(Path, Matrix3x2)"/>).</description></item>
/// <item><description><c>StrokePath</c>: the fill bounds grown by half the width times the reach factor of the style, times the largest
/// stretch (the larger singular value) of the current transform. The reach factor is the miter limit for miter joins (a miter tip lies at
/// most <c>MiterLimit · width / 2</c> from its vertex), √2 for square caps (the corner of a square cap) and 1 otherwise, the largest that
/// applies. A hairline (width 0) is drawn one device pixel wide whatever the transform, so its bounds are the fill bounds grown by 1 pt in
/// the space of the builder.</description></item>
/// <item><description><c>DrawGlyphRun</c> and <c>PushClipGlyphs</c>: the union, over the glyphs, of the cell of the glyph (from its pen
/// position along its advance, and from the ascender to the descender of the face; the vertical metrics across the column for a vertical
/// run) and the bounds of its outline placed by <see cref="GlyphRunGeometry"/>, so that marks that leave the cell (accents, italic
/// overhang) are covered. A stroke grows the box as for <c>StrokePath</c>. A glyph-run resource that is not a <see cref="GlyphRun"/> has
/// unknown extent and is unbounded.</description></item>
/// <item><description><c>DrawImage</c>: the unit square under the image matrix and the current transform.</description></item>
/// <item><description><c>DrawList</c>: the content bounds of the sub-list under the draw matrix and the current transform.</description></item>
/// <item><description><c>Link</c>: the bounds of the region path under the current transform. A link paints nothing and is not clipped,
/// but it counts toward the bounds of the scopes around it, so that element annotations of links have bounds.</description></item>
/// </list>
/// <para>
/// <b>Clips.</b> The bounds of every painting command are intersected with the bounds of the clips that are open around it. A scope's
/// opening and closing commands both store the bounds of the whole scope: the union of the bounds of the commands inside. A layer is the
/// exception: the union of the painting commands inside it is intersected with the bounds hint of the layer
/// (<see cref="LayerParams.Bounds"/>, which the producer declares conservative), grown by the effect bounds of the layer
/// (<see cref="EffectBounds.Compute(RectangleF, EffectStack)"/>, S03.05), and intersected with the layer clip and the clips open around
/// the layer. Because a shadow can move content from outside the clip into it, the commands inside a layer with effects are not
/// intersected with the clips around the layer; the clips apply to the result instead.
/// </para>
/// <para>
/// <b>Numbers.</b> The geometry is evaluated in <see cref="double"/> from the stored <see cref="float"/> values, with arithmetic and
/// <see cref="Math.Sqrt(double)"/> only, and rounded outward to <see cref="float"/> once per stored rectangle, so the bounds are the same
/// on every platform. An edge beyond ±2^126 points is clamped to ±2^126, which keeps the width of an unbounded rectangle finite; nothing
/// that far from the page can be seen. A command that paints nothing (an empty path, a scope without content) has the empty
/// rectangle <c>default(RectangleF)</c>, and a command whose clip excludes it has the same.
/// </para>
/// <para>
/// <b>Effects inside sub-lists.</b> Effect lengths are page-space points (spec 03 section 4.5). Inside a sub-list the effect bounds are
/// computed in the space of the sub-list and transformed with its content, which is exact when the sub-list is drawn without scaling.
/// </para>
/// <para>Not thread-safe; each builder, page or sub-list, owns one tracker.</para>
/// </remarks>
internal sealed class BoundsTracker
{
    // The reach of a square cap: the corner of the cap square lies √2 half-widths from the end of the centerline.
    private const double SquareCapFactor = 1.4142135623730951;

    // A hairline is drawn one device pixel wide; one point is at least one device pixel at 72 DPI and above (spec 03 section 6.3).
    private const double HairlineReach = 1.0;

    // Glyph runs with up to this many glyphs place their origins on the stack.
    private const int StackGlyphs = 64;

    // Positions and sizes beyond this magnitude are treated as unbounded instead of being placed by GlyphRunGeometry, whose
    // matrices must stay in the float range.
    private const double PlacementLimit = 1e30;

    private readonly PooledBuffer<RectangleF> _bounds = new();
    private readonly List<Frame> _frames = [];
    private Box _clip = Box.Unbounded;
    private Box _rootPaint = Box.Empty;
    private Box _rootMarks = Box.Empty;

    /// <summary>Gets the number of commands that have bounds; it equals the command count of the builder.</summary>
    internal int Count => _bounds.Count;

    /// <summary>Gets the bounds of everything recorded at the outermost level: the content bounds of a sub-list.</summary>
    internal Box Total => Box.Union(_rootPaint, _rootMarks);

    /// <summary>
    /// Gets a value that tells whether the clips that are open now leave no point, so that nothing drawn here can be seen (FR-DLS-018).
    /// </summary>
    internal bool IsClipEmpty => _clip.IsEmpty;

    /// <summary>Gets the stored bounds of one command.</summary>
    /// <param name="index">The index of the command.</param>
    internal RectangleF this[int index] => _bounds[index];

    /// <summary>Returns the bounds of every command as a new array.</summary>
    /// <returns>One rectangle per command.</returns>
    internal RectangleF[] ToArray()
    {
        return _bounds.ToArray();
    }

    /// <summary>Makes room for a number of commands at once.</summary>
    /// <param name="count">The number that is expected; a hint.</param>
    internal void EnsureCapacity(int count)
    {
        _bounds.EnsureCapacity(count);
    }

    /// <summary>Forgets every command, for a builder that starts the next page.</summary>
    internal void Clear()
    {
        _bounds.Clear();
        _frames.Clear();
        _clip = Box.Unbounded;
        _rootPaint = Box.Empty;
        _rootMarks = Box.Empty;
    }

    /// <summary>Records the bounds of a painting command; they are intersected with the open clips.</summary>
    /// <param name="box">The bounds of what the command paints, in the space of the builder.</param>
    internal void Paint(Box box)
    {
        var clipped = Box.Intersect(box, _clip);
        _bounds.Add(clipped.ToRectangle());
        if (_frames.Count == 0)
        {
            _rootPaint = Box.Union(_rootPaint, clipped);
        }
        else
        {
            ref Frame frame = ref Innermost();
            frame.Paint = Box.Union(frame.Paint, clipped);
        }
    }

    /// <summary>Records the bounds of a command that paints nothing but marks an area (a link); they are not clipped.</summary>
    /// <param name="box">The marked area in the space of the builder.</param>
    internal void Mark(Box box)
    {
        _bounds.Add(box.ToRectangle());
        if (_frames.Count == 0)
        {
            _rootMarks = Box.Union(_rootMarks, box);
        }
        else
        {
            ref Frame frame = ref Innermost();
            frame.Marks = Box.Union(frame.Marks, box);
        }
    }

    /// <summary>Opens a scope that neither clips nor composites: a transform, tag, artifact or element scope.</summary>
    internal void OpenScope()
    {
        Open(FrameKind.Plain, _clip, null, Box.Unbounded);
    }

    /// <summary>Opens a clip scope: the commands inside are intersected with the bounds of the clip.</summary>
    /// <param name="clip">The bounds of the clip path or glyph outlines in the space of the builder.</param>
    internal void OpenClip(Box clip)
    {
        Box saved = _clip;
        Open(FrameKind.Plain, saved, null, Box.Unbounded);
        _clip = Box.Intersect(saved, clip);
    }

    /// <summary>Opens a layer scope.</summary>
    /// <param name="parameters">The parameters of the layer.</param>
    /// <param name="layerClip">The bounds of the layer clip in the space of the builder, or <see cref="Box.Unbounded"/> for none.</param>
    internal void OpenLayer(LayerParams parameters, Box layerClip)
    {
        Box saved = _clip;
        Open(FrameKind.Layer, saved, parameters, layerClip);
        if (parameters.Effects is { IsEmpty: false })
        {
            _clip = Box.Unbounded;
        }
    }

    /// <summary>Closes the innermost scope after its closing command was recorded, and stores the scope bounds for both commands.</summary>
    internal void Close()
    {
        Frame frame = _frames[^1];
        _frames.RemoveAt(_frames.Count - 1);
        _clip = frame.SavedClip;
        Box paint = frame.Kind == FrameKind.Layer ? LayerResult(frame) : frame.Paint;
        RectangleF bounds = Box.Union(paint, frame.Marks).ToRectangle();
        _bounds[frame.OpeningIndex] = bounds;
        _bounds.Add(bounds);
        if (_frames.Count == 0)
        {
            _rootPaint = Box.Union(_rootPaint, paint);
            _rootMarks = Box.Union(_rootMarks, frame.Marks);
        }
        else
        {
            ref Frame outer = ref Innermost();
            outer.Paint = Box.Union(outer.Paint, paint);
            outer.Marks = Box.Union(outer.Marks, frame.Marks);
        }
    }

    /// <summary>Gets the bounds of a filled path, or of a path used as a clip or link region.</summary>
    /// <param name="path">The path.</param>
    /// <param name="transform">The current transform.</param>
    /// <returns>The tight bounds of the transformed path; empty for a path without verbs.</returns>
    internal static Box OfPath(Path path, Matrix3x2 transform)
    {
        if (path.IsEmpty)
        {
            return Box.Empty;
        }

        var local = Box.Of(path.Bounds);
        if (transform.IsIdentity)
        {
            return local;
        }

        // The image of the bounding box contains the image of the path. When it stays well inside the float range, the tight bounds of
        // the transformed path can be computed without a point overflowing; otherwise the image of the box is the (looser) answer.
        Box image = local.Transform(transform);
        return image.FitsInFloat ? Box.Of(PathBounds.Compute(path, transform)) : image;
    }

    /// <summary>Gets the bounds of a stroked path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="stroke">The stroke style.</param>
    /// <param name="transform">The current transform.</param>
    /// <returns>The path bounds grown by the reach of the stroke; see the remarks of <see cref="BoundsTracker"/>.</returns>
    internal static Box OfStroke(Path path, StrokeStyle stroke, Matrix3x2 transform)
    {
        Box box = OfPath(path, transform);
        return stroke.IsHairline ? box.Inflate(HairlineReach) : box.Inflate(StrokeReach(stroke) * LargestStretch(transform));
    }

    /// <summary>Gets the bounds of an image: the unit square under the image matrix and the current transform.</summary>
    /// <param name="image">The matrix that maps the unit square to the destination in the current space.</param>
    /// <param name="transform">The current transform.</param>
    /// <returns>The bounds of the destination parallelogram.</returns>
    internal static Box OfImage(Matrix3x2 image, Matrix3x2 transform)
    {
        return new Box(0.0, 0.0, 1.0, 1.0).Transform(image, transform);
    }

    /// <summary>Gets the bounds of a drawn sub-list: its content bounds under the draw matrix and the current transform.</summary>
    /// <param name="content">The content bounds of the sub-list in its own space.</param>
    /// <param name="matrix">The matrix of the <c>DrawList</c> command.</param>
    /// <param name="transform">The current transform.</param>
    /// <returns>The bounds in the space of the builder.</returns>
    internal static Box OfSubList(Box content, Matrix3x2 matrix, Matrix3x2 transform)
    {
        return content.Transform(matrix, transform);
    }

    /// <summary>Gets the bounds of a glyph run, optionally stroked.</summary>
    /// <param name="glyphRun">The glyph-run resource; anything but a <see cref="GlyphRun"/> is unbounded.</param>
    /// <param name="stroke">The stroke style of the glyph outlines, or <see langword="null"/> for none.</param>
    /// <param name="transform">The current transform.</param>
    /// <returns>The bounds in the space of the builder; see the remarks of <see cref="BoundsTracker"/>.</returns>
    internal static Box OfGlyphRun(object glyphRun, StrokeStyle? stroke, Matrix3x2 transform)
    {
        if (glyphRun is not GlyphRun run)
        {
            return Box.Unbounded;
        }

        Box local = GlyphBox(run);
        if (stroke is { IsHairline: false })
        {
            local = local.Inflate(StrokeReach(stroke));
        }

        Box box = local.Transform(transform);
        return stroke is { IsHairline: true } ? box.Inflate(HairlineReach) : box;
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

    // The larger singular value of the linear part: the longest image of a unit vector, so a disc of radius r maps into a disc of
    // radius r times this value. sigma^2 = (S + sqrt(S^2 - 4 D^2)) / 2 with S the sum of the squared entries and D the determinant.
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

    // The union of the cells and the placed outline bounds of the glyphs, in the space of the run.
    private static Box GlyphBox(GlyphRun run)
    {
        int count = run.GlyphCount;
        if (count == 0)
        {
            return Box.Empty;
        }

        double size = run.EmSize;
        if (size > PlacementLimit)
        {
            return Box.Unbounded;
        }

        PointF[]? rentedOrigins = null;
        Matrix3x2[]? rentedMatrices = null;
        Span<PointF> origins = count <= StackGlyphs ? stackalloc PointF[StackGlyphs] : (rentedOrigins = ArrayPool<PointF>.Shared.Rent(count));
        try
        {
            run.CopyGlyphOrigins(origins);
            ReadOnlySpan<float> advances = run.Positions.Advances;
            for (int i = 0; i < count; i++)
            {
                if (!(Math.Abs(origins[i].X) < PlacementLimit && Math.Abs(origins[i].Y) < PlacementLimit))
                {
                    return Box.Unbounded;
                }
            }

            Box box = CellBox(run, origins[..count], advances);
            Span<Matrix3x2> matrices = count <= StackGlyphs ? stackalloc Matrix3x2[StackGlyphs] : (rentedMatrices = ArrayPool<Matrix3x2>.Shared.Rent(count));
            SyntheticStyle style = run.SyntheticStyle;
            GlyphRunGeometry.CopyGlyphTransforms(run, style, matrices);
            double boldReach = style.BoldWidth * 0.5;
            IFontFaceRef face = run.Face;
            for (int i = 0; i < count; i++)
            {
                Path outline = face.GetOutline(run.GetGlyphId(i));
                if (!outline.IsEmpty)
                {
                    // An emboldened glyph grows by half the bold width on every side, in em units (the stroke has round joins).
                    box = Box.Union(box, Box.Of(outline.Bounds).Inflate(boldReach).Transform(matrices[i]));
                }
            }

            return box;
        }
        finally
        {
            if (rentedOrigins is not null)
            {
                ArrayPool<PointF>.Shared.Return(rentedOrigins);
            }

            if (rentedMatrices is not null)
            {
                ArrayPool<Matrix3x2>.Shared.Return(rentedMatrices);
            }
        }
    }

    // The cells of the glyphs: along the advance from the pen, and across the line from the ascender to the descender (horizontal), or
    // across the column from the vertical descender to the vertical ascender (vertical).
    private static Box CellBox(GlyphRun run, ReadOnlySpan<PointF> origins, ReadOnlySpan<float> advances)
    {
        double size = run.EmSize;
        FontFaceMetrics metrics = run.Face.Metrics;
        bool vertical = run.Orientation == GlyphOrientation.Vertical;
        double across0 = size * (vertical ? metrics.VerticalDescender : -metrics.Ascender);
        double across1 = size * (vertical ? metrics.VerticalAscender : -metrics.Descender);
        Box box = Box.Empty;
        for (int i = 0; i < origins.Length; i++)
        {
            double x = origins[i].X;
            double y = origins[i].Y;
            double advance = advances[i];
            box = vertical
                ? box.Include(x + across0, y).Include(x + across1, y + advance)
                : box.Include(x, y + across0).Include(x + advance, y + across1);
        }

        return box;
    }

    private void Open(FrameKind kind, Box savedClip, LayerParams? parameters, Box layerClip)
    {
        _frames.Add(new Frame(kind, _bounds.Count, savedClip, parameters ?? default, layerClip));
        _bounds.Add(default);
    }

    private ref Frame Innermost()
    {
        return ref CollectionsMarshal.AsSpan(_frames)[^1];
    }

    // The bounds of a closed layer: its content within the bounds hint, grown by the effects, within the layer clip and the outer clips.
    private static Box LayerResult(Frame frame)
    {
        Box content = frame.Paint;
        LayerParams parameters = frame.Parameters;
        if (parameters.Bounds is { } hint)
        {
            content = Box.Intersect(content, Box.Of(hint));
        }

        if (parameters.Effects is { IsEmpty: false } effects && !content.IsEmpty)
        {
            content = content.IsUnbounded ? Box.Unbounded : Box.OfRounded(EffectBounds.Compute(content.ToRectangle(), effects));
        }

        return Box.Intersect(Box.Intersect(content, frame.LayerClip), frame.SavedClip);
    }

    private enum FrameKind
    {
        Plain,
        Layer,
    }

    // An open scope: where its opening command is, the clip that was current before it, and what was recorded inside it so far.
    private struct Frame
    {
        public Frame(FrameKind kind, int openingIndex, Box savedClip, LayerParams parameters, Box layerClip)
        {
            Kind = kind;
            OpeningIndex = openingIndex;
            SavedClip = savedClip;
            Parameters = parameters;
            LayerClip = layerClip;
            Paint = Box.Empty;
            Marks = Box.Empty;
        }

        public FrameKind Kind { get; }

        public int OpeningIndex { get; }

        public Box SavedClip { get; }

        public LayerParams Parameters { get; }

        public Box LayerClip { get; }

        public Box Paint { get; set; }

        public Box Marks { get; set; }
    }

    /// <summary>
    /// An axis-aligned box in <see cref="double"/> precision. <see cref="Empty"/> contains nothing and is the identity of
    /// <see cref="Union"/>; <see cref="Unbounded"/> contains everything and is the identity of <see cref="Intersect"/>. A box of zero
    /// width or height (a horizontal line) is not empty: it has a place.
    /// </summary>
    internal readonly struct Box
    {
        // The edges are clamped to ±2^126 when they become a RectangleF, so that the width of the widest box, 2^127, is finite.
        private const double Limit = 85070591730234615865843651857942052864.0;

        // A box whose corners stay below this magnitude can be computed in float without overflow.
        private const double FloatSafe = 1e37;

        internal Box(double left, double top, double right, double bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        /// <summary>Gets the box that contains nothing.</summary>
        internal static Box Empty => new(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);

        /// <summary>Gets the box that contains everything.</summary>
        internal static Box Unbounded => new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);

        internal double Left { get; }

        internal double Top { get; }

        internal double Right { get; }

        internal double Bottom { get; }

        /// <summary>Gets a value that tells whether the box contains no point.</summary>
        internal bool IsEmpty => !(Left <= Right && Top <= Bottom);

        /// <summary>Gets a value that tells whether a non-empty box has an infinite edge.</summary>
        internal bool IsUnbounded => !IsEmpty && (double.IsInfinity(Left) || double.IsInfinity(Top) || double.IsInfinity(Right) || double.IsInfinity(Bottom));

        // Whether the box is non-empty and every edge is well inside the float range.
        internal bool FitsInFloat => !IsEmpty && Math.Abs(Left) < FloatSafe && Math.Abs(Top) < FloatSafe && Math.Abs(Right) < FloatSafe && Math.Abs(Bottom) < FloatSafe;

        /// <summary>Gets the box of a rectangle; a negative extent is normalized, and a rectangle that is not finite is unbounded.</summary>
        internal static Box Of(RectangleF rectangle)
        {
            if (!rectangle.IsFinite)
            {
                return Unbounded;
            }

            double x0 = rectangle.X;
            double y0 = rectangle.Y;
            double x1 = x0 + rectangle.Width;
            double y1 = y0 + rectangle.Height;
            return new Box(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1));
        }

        /// <summary>
        /// Gets the box of a rectangle whose edges were rounded to the nearest float (as <see cref="EffectBounds"/> rounds them), grown by
        /// a few units in the last place so that it is not smaller than the exact value.
        /// </summary>
        internal static Box OfRounded(RectangleF rectangle)
        {
            Box box = Of(rectangle);
            if (box.IsUnbounded)
            {
                return box;
            }

            double largest = Math.Max(Math.Max(Math.Abs(box.Left), Math.Abs(box.Right)), Math.Max(Math.Abs(box.Top), Math.Abs(box.Bottom)));
            double slack = largest * (1.0 / (1 << 21));
            return box.Inflate(slack);
        }

        /// <summary>Gets the smallest box that contains both boxes; an empty box is ignored.</summary>
        internal static Box Union(Box a, Box b)
        {
            return new Box(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
        }

        /// <summary>Gets the shared part of both boxes, or <see cref="Empty"/> when they share no point.</summary>
        internal static Box Intersect(Box a, Box b)
        {
            var box = new Box(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
            return box.IsEmpty ? Empty : box;
        }

        /// <summary>Gets the box grown by a point.</summary>
        internal Box Include(double x, double y)
        {
            return new Box(Math.Min(Left, x), Math.Min(Top, y), Math.Max(Right, x), Math.Max(Bottom, y));
        }

        /// <summary>Gets the box with every edge moved outward by an amount; an empty box stays empty.</summary>
        internal Box Inflate(double amount)
        {
            return IsEmpty ? Empty : new Box(Left - amount, Top - amount, Right + amount, Bottom + amount);
        }

        /// <summary>Gets the bounds of the image of the box under a matrix (row-vector convention).</summary>
        internal Box Transform(Matrix3x2 matrix)
        {
            return Transform(matrix, Matrix3x2.Identity);
        }

        /// <summary>Gets the bounds of the image of the box under one matrix and then another, applied to each corner in turn.</summary>
        internal Box Transform(Matrix3x2 first, Matrix3x2 second)
        {
            if (IsEmpty || IsUnbounded)
            {
                return this;
            }

            Box result = Empty;
            for (int corner = 0; corner < 4; corner++)
            {
                double x = (corner & 1) == 0 ? Left : Right;
                double y = (corner & 2) == 0 ? Top : Bottom;
                double x1 = (x * first.M11) + (y * first.M21) + first.M31;
                double y1 = (x * first.M12) + (y * first.M22) + first.M32;
                double x2 = (x1 * second.M11) + (y1 * second.M21) + second.M31;
                double y2 = (x1 * second.M12) + (y1 * second.M22) + second.M32;
                result = result.Include(x2, y2);
            }

            return result;
        }

        /// <summary>
        /// Rounds the box outward to a <see cref="RectangleF"/>: the left and top edges are not above the exact ones, the right and bottom
        /// edges not below, after clamping to ±2^126. An empty box is <c>default(RectangleF)</c>.
        /// </summary>
        internal RectangleF ToRectangle()
        {
            if (IsEmpty)
            {
                return default;
            }

            float left = RoundDown(Math.Clamp(Left, -Limit, Limit));
            float top = RoundDown(Math.Clamp(Top, -Limit, Limit));
            float right = RoundUp(Math.Clamp(Right, -Limit, Limit));
            float bottom = RoundUp(Math.Clamp(Bottom, -Limit, Limit));
            return new RectangleF(left, top, Extent(left, right), Extent(top, bottom));
        }

        private static float RoundDown(double value)
        {
            float rounded = (float)value;
            return rounded > value ? MathF.BitDecrement(rounded) : rounded;
        }

        private static float RoundUp(double value)
        {
            float rounded = (float)value;
            return rounded < value ? MathF.BitIncrement(rounded) : rounded;
        }

        // The extent along one axis: the float width must reach the upper edge when added to the lower one.
        private static float Extent(float low, float high)
        {
            float extent = (float)((double)high - low);
            while (low + extent < high)
            {
                extent = MathF.BitIncrement(extent);
            }

            return extent;
        }
    }
}
