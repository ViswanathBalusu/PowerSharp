// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>A region object of the object table: rectangles in the units of the record that made it.</summary>
internal sealed record GdiRegion(RectangleF[] Rectangles);

/// <summary>
/// The playback device context with the operations that EMF and WMF records share (FR-IMG-392 to FR-IMG-400): the players decode records and
/// call it.
/// </summary>
internal sealed class GdiPlayer
{
    private readonly Stack<DeviceContext> _saved = [];
    private readonly MetafileText? _text;
    private GdiPen? _bracketPen;
    private ClipRegion? _clipSource;
    private ClipRegion? _metaSource;
    private ClipRegion _effectiveClip = ClipRegion.Unbounded;

    internal GdiPlayer(MetafileCanvas canvas, DeviceResolution resolution, ObjectTable objects)
    {
        Canvas = canvas;
        Resolution = resolution;
        Objects = objects;
        _text = canvas.Session.Fonts is { } fonts ? new MetafileText(new LogFontResolver(fonts)) : null;
    }

    internal DeviceContext Dc { get; private set; } = new();

    internal MetafileCanvas Canvas { get; }

    internal MetafileSession Session => Canvas.Session;

    internal DeviceResolution Resolution { get; }

    internal ObjectTable Objects { get; }

    /// <summary>Gets the image in device units.</summary>
    internal RectangleF Frame { get; init; }

    internal PathBracket Bracket { get; } = new();

    /// <summary>Gets the transparency idioms of the file, or <see langword="null"/>.</summary>
    internal RopIdiomDetector? Idioms { get; init; }

    /// <summary>Gets or sets a value that tells whether records only change the state, because others draw the image.</summary>
    internal bool IsMuted { get; set; }

    internal Matrix3x2 PageToDevice => MappingTransform.PageToDevice(Dc, Resolution);

    internal Matrix3x2 LogicalToDevice => RtlLayout.Apply(Dc, UnmirroredToDevice, DeviceWidth);

    /// <summary>Gets the transform without the mirroring of a right-to-left layout.</summary>
    internal Matrix3x2 UnmirroredToDevice => MappingTransform.Multiply(Dc.World, PageToDevice);

    /// <summary>Gets the width of the reference device, at which a right-to-left layout mirrors.</summary>
    internal float DeviceWidth { get; init; }

    internal FillRule FillRule => Dc.PolygonFillMode == 2 ? FillRule.NonZero : FillRule.EvenOdd;

    /// <summary>Gets a value that tells whether arcs turn as the device shows them and not as logical space does.</summary>
    /// <remarks>GDI plays enhanced metafiles in the advanced graphics mode, where arcs mirror with the transform, and Windows metafiles in the other one.</remarks>
    internal bool ArcsFollowDevice { get; init; }

    /// <summary>Gets a value that tells whether the file is drawn as GDI does and not as its smooth successor (<see cref="DrawingStyle"/>).</summary>
    internal bool DrawsLikeGdi => Canvas.DrawsLikeGdi;

    private bool IsMirrored => ArcsFollowDevice && LogicalToDevice.GetDeterminant() < 0;

    // The clip of the device context inside the meta region.
    private ClipRegion EffectiveClip
    {
        get
        {
            if (!ReferenceEquals(_clipSource, Dc.Clip) || !ReferenceEquals(_metaSource, Dc.MetaRegion))
            {
                _clipSource = Dc.Clip;
                _metaSource = Dc.MetaRegion;
                _effectiveClip = CombineOrKeep(Dc.MetaRegion, Dc.Clip, RegionOperation.And);
            }

            return _effectiveClip;
        }
    }

    /// <summary>Saves the state.</summary>
    /// <returns><see langword="false"/> when the stack is as deep as the limits allow.</returns>
    internal bool Save()
    {
        if (_saved.Count >= Session.Limits.MaxStateDepth)
        {
            return false;
        }

        _saved.Push(Dc.Clone());
        return true;
    }

    /// <summary>Restores a state: a negative number counts back from the current one, a positive number names a level.</summary>
    internal bool Restore(int level)
    {
        long target = level < 0 ? (long)_saved.Count + level : (long)level - 1;
        if (level == 0 || target < 0 || target >= _saved.Count)
        {
            return false;
        }

        while (_saved.Count > target)
        {
            Dc = _saved.Pop();
        }

        return true;
    }

    /// <summary>Selects a stock object or an object of the table (FR-IMG-395).</summary>
    internal bool Select(uint index)
    {
        switch ((index & StockObjects.Flag) != 0 ? StockObjects.Get(index) : Objects.Get(index))
        {
            case GdiPen pen:
                Dc.Pen = pen;
                return true;
            case GdiBrush brush:
                Dc.Brush = brush;
                return true;
            case LogFont font:
                Dc.Font = font;
                return true;
            case LogicalPalette palette:
                Dc.Palette = palette;
                return true;
            case GdiRegion region:
                SelectRegion(region);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Deletes an object. One that is selected gives way to the default of its kind.</summary>
    internal bool Delete(uint index)
    {
        object? removed = Objects.Remove(index);
        if (ReferenceEquals(removed, Dc.Pen))
        {
            Dc.Pen = StockObjects.BlackPen;
        }
        else if (ReferenceEquals(removed, Dc.Brush))
        {
            Dc.Brush = StockObjects.WhiteBrush;
        }
        else if (ReferenceEquals(removed, Dc.Font))
        {
            Dc.Font = StockObjects.SystemFont;
        }
        else if (ReferenceEquals(removed, Dc.Palette))
        {
            Dc.Palette = LogicalPalette.Default;
        }

        return removed is not null;
    }

    /// <summary>Replaces a palette and, when it is selected, the one of the device context.</summary>
    internal bool ReplacePalette(uint index, Func<LogicalPalette, LogicalPalette?> change)
    {
        if (Objects.Get(index) is not LogicalPalette old || change(old) is not { } changed)
        {
            return false;
        }

        _ = Objects.TrySet(index, changed);
        if (ReferenceEquals(Dc.Palette, old))
        {
            Dc.Palette = changed;
        }

        return true;
    }

    /// <summary>Multiplies an extent by a ratio, in the two modes that let the extents change.</summary>
    internal bool ScaleExtent(bool viewport, Vector2 numerator, Vector2 denominator)
    {
        if (denominator.X == 0 || denominator.Y == 0)
        {
            return false;
        }

        if (Dc.MapMode is not (MapMode.Isotropic or MapMode.Anisotropic))
        {
            return true;
        }

        Vector2 extent = (viewport ? Dc.ViewportExtent : Dc.WindowExtent) * numerator / denominator;
        if (extent.X == 0 || extent.Y == 0 || !float.IsFinite(extent.X) || !float.IsFinite(extent.Y))
        {
            return false;
        }

        if (viewport)
        {
            Dc.ViewportExtent = extent;
        }
        else
        {
            Dc.WindowExtent = extent;
        }

        return true;
    }

    internal void MoveTo(Vector2 point)
    {
        Dc.Position = point;
        Bracket.Break();
    }

    internal void LineTo(Vector2 point)
    {
        ContinueWith(new PathBuilder().MoveTo(Dc.Position).LineTo(point).ToPath(), point);
    }

    /// <summary>Draws or records a line that starts at the current position and moves it to its end.</summary>
    internal void ContinueWith(Path logical, Vector2 end)
    {
        Path device = PathTransform.Transform(logical, LogicalToDevice);
        Dc.Position = end;
        if (Bracket.IsOpen)
        {
            Bracket.Continue(device);
        }
        else
        {
            Paint(device, false, true, FillRule);
        }
    }

    /// <summary>Draws or records figures.</summary>
    internal void Draw(Path logical, bool fill, bool stroke = true)
    {
        Path device = PathTransform.Transform(logical, LogicalToDevice);
        if (Bracket.IsOpen)
        {
            Bracket.Add(device);
        }
        else
        {
            Paint(device, fill, stroke, FillRule);
        }
    }

    internal void Rectangle(GdiBox box)
    {
        // GDI gives the corners of rectangles miters when the pen is a simple one, whose other joins are round.
        Path path = GdiArcs.Rectangle(InsideFrame(box));
        if (Bracket.IsOpen || Dc.Pen.IsExtended)
        {
            Draw(path, true);
        }
        else
        {
            Paint(PathTransform.Transform(path, LogicalToDevice), true, true, FillRule, hasMiters: true);
        }
    }

    internal void RoundRectangle(GdiBox box, Vector2 corner)
    {
        Draw(GdiArcs.RoundRectangle(InsideFrame(box), corner), true);
    }

    internal void Ellipse(GdiBox box)
    {
        Draw(GdiArcs.Ellipse(InsideFrame(box)), true);
    }

    /// <summary>Draws an arc, a chord or a pie.</summary>
    internal void Arc(GdiBox box, Vector2 start, Vector2 end, ArcClosing closing)
    {
        GdiBox bounds = closing == ArcClosing.None ? box : InsideFrame(box);
        if (GdiArcs.Arc(bounds, start, end, Dc.ArcClockwise, IsMirrored, closing, out _) is { } path)
        {
            Draw(path, closing != ArcClosing.None);
        }
    }

    /// <summary>Draws a line to the start of an arc and the arc, and moves the current position to its end.</summary>
    internal void ArcTo(GdiBox box, Vector2 start, Vector2 end)
    {
        if (GdiArcs.Arc(box, start, end, Dc.ArcClockwise, IsMirrored, ArcClosing.None, out Vector2 last) is { } arc)
        {
            ContinueWith(Join(Dc.Position, arc), last);
        }
    }

    /// <summary>Draws a line to the start of an arc of a circle and the arc. Angles are in degrees, against the clock while y points down.</summary>
    internal void AngleArc(Vector2 center, float radius, float start, float sweep)
    {
        const double Radian = Math.PI / 180;
        float from = (float)(-Math.IEEERemainder(start, 360) * Radian);
        float turn = (float)(-Math.Clamp(sweep, -360, 360) * Radian);
        var radii = new Vector2(radius);
        var arc = new PathBuilder().MoveTo(Dc.Position).LineTo(GdiArcs.PointAt(center, radii, from)).ArcTo(center, radii, 0f, from, turn).ToPath();
        ContinueWith(arc, GdiArcs.PointAt(center, radii, from + (float)(-(double)sweep % 360 * Radian)));
    }

    /// <summary>Sets one pixel of the device.</summary>
    internal void SetPixel(Vector2 point, uint color)
    {
        if (IsMuted)
        {
            return;
        }

        var device = Vector2.Transform(point, LogicalToDevice);
        Canvas.SetClip(EffectiveClip);
        Canvas.Fill(ClipRegion.BuildPath([new RectangleF(MathF.Floor(device.X), MathF.Floor(device.Y), 1, 1)]), FillRule.NonZero, MetafileCanvas.Solid(Dc.Palette.Resolve(color)));
    }

    internal void BeginPath()
    {
        _bracketPen = Dc.Pen;
        Bracket.Begin();
    }

    /// <summary>Paints the path of the device context and discards it.</summary>
    internal void PaintBracket(bool fill, bool stroke)
    {
        Path path = Bracket.Take();
        Paint(fill && stroke ? CloseFigures(path) : path, fill, stroke, FillRule);
    }

    internal void FlattenBracket()
    {
        Bracket.Replace(PathBracket.Flatten);
    }

    /// <summary>Replaces the path by the outline of its stroke with the pen that was selected when the path was begun (measured with GDI).</summary>
    internal void WidenBracket()
    {
        StrokeStyle style = CreateStroke(_bracketPen ?? Dc.Pen, out bool isGeometric, out bool isUniform);
        if (!isGeometric)
        {
            style = new StrokeStyle(1f, StrokeCap.Flat, StrokeJoin.Miter, style.MiterLimit, style.DashArray);
        }

        Matrix3x2 toDevice = LogicalToDevice;
        var linear = new Matrix3x2(toDevice.M11, toDevice.M12, toDevice.M21, toDevice.M22, 0, 0);
        Bracket.Replace(path => !isGeometric || isUniform || !Matrix3x2.Invert(linear, out Matrix3x2 inverse)
            ? Stroker.Stroke(path, style, Matrix3x2.Identity, PathBracket.FlatteningTolerance)
            : Stroker.Stroke(PathTransform.Transform(path, inverse), style, linear, PathBracket.FlatteningTolerance));
    }

    /// <summary>Combines the clip with the inside of the path of the device context.</summary>
    internal void ClipToBracket(uint mode)
    {
        CombineClip(ClipRegion.FromPath(Bracket.Take(), FillRule), mode);
    }

    /// <summary>Combines the clip with a rectangle in logical units.</summary>
    internal void ClipRectangle(GdiBox box, RegionOperation operation)
    {
        Dc.Clip = CombineOrKeep(Dc.Clip, LogicalRegion([ToRectangle(box)]), operation);
    }

    internal void OffsetClip(Vector2 offset)
    {
        Dc.Clip = Dc.Clip.Offset(Vector2.TransformNormal(offset, LogicalToDevice));
    }

    /// <summary>Combines the clip with a region in device units by one of the RGN_* modes.</summary>
    /// <returns><see langword="false"/> for an unknown mode.</returns>
    internal bool CombineClip(ClipRegion region, uint mode)
    {
        switch (mode)
        {
            case 1:
                Dc.Clip = CombineOrKeep(Dc.Clip, region, RegionOperation.And);
                return true;
            case 2:
                Dc.Clip = CombineOrKeep(Dc.Clip, region, RegionOperation.Or);
                return true;
            case 3:
                Dc.Clip = CombineOrKeep(Dc.Clip, region, RegionOperation.Xor);
                return true;
            case 4:
                Dc.Clip = CombineOrKeep(Dc.Clip, region, RegionOperation.Exclude);
                return true;
            case 5:
                Dc.Clip = region;
                return true;
            default:
                return false;
        }
    }

    internal void ResetClip()
    {
        Dc.Clip = ClipRegion.Unbounded;
    }

    /// <summary>Makes a region object the clip. Its rectangles are in device units.</summary>
    internal void SelectRegion(GdiRegion region)
    {
        Dc.Clip = ClipRegion.FromRectangles(region.Rectangles);
    }

    internal void SetMetaRegion()
    {
        Dc.MetaRegion = CombineOrKeep(Dc.MetaRegion, Dc.Clip, RegionOperation.And);
        Dc.Clip = ClipRegion.Unbounded;
    }

    /// <summary>Fills rectangles in logical units with a brush.</summary>
    internal void FillRegion(RectangleF[] rectangles, GdiBrush brush)
    {
        FillRegion(LogicalRegion(rectangles), brush);
    }

    /// <summary>Fills the border inside a region with a brush.</summary>
    internal void FrameRegion(RectangleF[] rectangles, GdiBrush brush, Vector2 thickness)
    {
        ClipRegion region = LogicalRegion(rectangles);
        Matrix3x2 m = LogicalToDevice;
        float x = (MathF.Abs(m.M11) * MathF.Abs(thickness.X)) + (MathF.Abs(m.M21) * MathF.Abs(thickness.Y));
        float y = (MathF.Abs(m.M12) * MathF.Abs(thickness.X)) + (MathF.Abs(m.M22) * MathF.Abs(thickness.Y));

        // A point is inside by more than the border when the region also covers the four corners around it.
        ClipRegion inner = region;
        foreach (Vector2 corner in (ReadOnlySpan<Vector2>)[new(x, y), new(-x, y), new(x, -y), new(-x, -y)])
        {
            inner = CombineOrKeep(inner, region.Offset(corner), RegionOperation.And);
        }

        FillRegion(CombineOrKeep(region, inner, RegionOperation.Exclude), brush);
    }

    internal void InvertRegion(RectangleF[] rectangles)
    {
        if (IsMuted)
        {
            return;
        }

        Canvas.SetClip(EffectiveClip);
        Canvas.BeginBlend(BlendMode.Difference);
        FillShape(LogicalRegion(rectangles), MetafileCanvas.Solid(0xFFFFFF));
        Canvas.EndBlend();
    }

    /// <summary>Prepares drawing that is neither a figure nor text: the clip is opened.</summary>
    internal void BeginDrawing()
    {
        Canvas.SetClip(EffectiveClip);
    }

    /// <summary>Draws text with its background rectangle.</summary>
    internal void DrawText(TextCall call)
    {
        if (IsMuted)
        {
            return;
        }

        if (!Bracket.IsOpen && call.Rectangle is { } box && (call.Options & TextCall.Opaque) != 0)
        {
            Canvas.SetClip(EffectiveClip);
            Canvas.Fill(PathTransform.Transform(GdiArcs.Rectangle(box), LogicalToDevice), FillRule.NonZero, MetafileCanvas.Solid(Dc.Palette.Resolve(Dc.BackgroundColor)));
        }

        if (call.Text.Length == 0 && call.Glyphs is not { Length: > 0 })
        {
            return;
        }

        if (_text is null)
        {
            Session.Approximated("text without fonts");
            return;
        }

        _text.Draw(this, call);
    }

    /// <summary>Opens the clip of text, which includes the rectangle of a clipped record.</summary>
    /// <returns><see langword="false"/> when nothing can be visible.</returns>
    internal bool BeginText(TextCall call)
    {
        ClipRegion clip = EffectiveClip;
        if (call.Rectangle is { } box && (call.Options & TextCall.Clipped) != 0)
        {
            clip = CombineOrKeep(clip, LogicalRegion([ToRectangle(box)]), RegionOperation.And);
        }

        Canvas.SetClip(clip);
        return !clip.IsEmpty;
    }

    /// <summary>Creates a path that starts at a point and goes on with a line to the first point of another path.</summary>
    internal static Path Join(Vector2 start, Path path)
    {
        PathBuilder builder = new PathBuilder().MoveTo(start);
        if (path.Points.Length > 0 && path.Points[0] != start)
        {
            _ = builder.LineTo(path.Points[0]);
        }

        PathBracket.Append(builder, path, true);
        return builder.ToPath();
    }

    private static RectangleF ToRectangle(GdiBox box)
    {
        return RectangleF.FromEdges(Math.Min(box.Left, box.Right), Math.Min(box.Top, box.Bottom), Math.Max(box.Left, box.Right), Math.Max(box.Top, box.Bottom));
    }

    private static Path CloseFigures(Path path)
    {
        var builder = new PathBuilder();
        int at = 0;
        PathVerb last = PathVerb.Close;
        foreach (PathVerb verb in path.Verbs)
        {
            if (verb == PathVerb.MoveTo && last is not (PathVerb.Close or PathVerb.MoveTo))
            {
                _ = builder.Close();
            }

            ReadOnlySpan<Vector2> p = path.Points[at..];
            switch (verb)
            {
                case PathVerb.MoveTo:
                    _ = builder.MoveTo(p[0]);
                    at++;
                    break;
                case PathVerb.LineTo:
                    _ = builder.LineTo(p[0]);
                    at++;
                    break;
                case PathVerb.QuadTo:
                    _ = builder.QuadTo(p[0], p[1]);
                    at += 2;
                    break;
                case PathVerb.CubicTo:
                    _ = builder.CubicTo(p[0], p[1], p[2]);
                    at += 3;
                    break;
                default:
                    _ = builder.Close();
                    break;
            }

            last = verb;
        }

        if (last is not (PathVerb.Close or PathVerb.MoveTo))
        {
            _ = builder.Close();
        }

        return builder.ToPath();
    }

    // The outline of a pen of the inside-frame style lies inside the shape. PowerPoint does that only where it draws as GDI does (measured).
    private GdiBox InsideFrame(GdiBox box)
    {
        return DrawsLikeGdi && Dc.Pen is { Style: PenLineStyle.InsideFrame, IsGeometric: true } pen ? box.Inset(pen.Width / 2f) : box;
    }

    private ClipRegion LogicalRegion(RectangleF[] rectangles)
    {
        return RegionData.ToRegion(rectangles, LogicalToDevice);
    }

    private ClipRegion CombineOrKeep(ClipRegion left, ClipRegion right, RegionOperation operation)
    {
        if (ClipRegion.Combine(left, right, operation) is { } result)
        {
            return result;
        }

        Session.Approximated("complex region");
        return left;
    }

    private void FillRegion(ClipRegion region, GdiBrush brush)
    {
        if (IsMuted)
        {
            return;
        }

        Canvas.SetClip(EffectiveClip);
        if (brush.CreatePaint(Canvas, Dc) is { } paint)
        {
            FillShape(region, paint);
        }
    }

    private void FillShape(ClipRegion region, Paint paint)
    {
        if (region.TryGetPath(out FillRule rule) is { } path)
        {
            Canvas.Fill(path, rule, paint);
            return;
        }

        int depth = Canvas.Builder.ScopeDepth;
        region.Open(Canvas.Builder);
        Canvas.Fill(ClipRegion.BuildPath([ClipRegion.Universe]), FillRule.NonZero, paint);
        Canvas.Builder.CloseScopesTo(depth);
    }

    private StrokeStyle CreateStroke(GdiPen pen, out bool isGeometric, out bool isUniform)
    {
        Matrix3x2 m = LogicalToDevice;
        float scale = GdiPen.MeanScale(m);
        float x = MathF.Sqrt((m.M11 * m.M11) + (m.M12 * m.M12));
        float y = MathF.Sqrt((m.M21 * m.M21) + (m.M22 * m.M22));
        float skew = MathF.Abs((m.M11 * m.M21) + (m.M12 * m.M22));
        isUniform = MathF.Abs(x - y) <= 1e-4f * Math.Max(x, y) && skew <= 1e-4f * x * y;
        return pen.CreateStroke(scale, isUniform ? scale : 1f, Dc.MiterLimit, Canvas.PixelLength, DrawsLikeGdi, out isGeometric);
    }

    // Paints figures in device space with the current brush and pen under the binary raster operation.
    private void Paint(Path device, bool fill, bool stroke, FillRule rule, bool hasMiters = false)
    {
        const int Black = 1;
        const int Not = 6;
        const int Nop = 11;
        const int White = 16;
        int rop = Dc.Rop2;
        if (IsMuted || device.IsEmpty || rop == Nop)
        {
            return;
        }

        if (rop is not (Black or Not or White or DeviceContext.CopyPen))
        {
            Session.Approximated("binary raster operation");
        }

        Paint? replacement = rop switch
        {
            Black => MetafileCanvas.Solid(0),
            White or Not => MetafileCanvas.Solid(0xFFFFFF),
            _ => null,
        };
        fill &= Dc.Brush.Kind != GdiBrushKind.Null;
        stroke &= !Dc.Pen.IsNull;
        if (!fill && !stroke)
        {
            return;
        }

        Canvas.SetClip(EffectiveClip);
        if (rop == Not)
        {
            Canvas.BeginBlend(BlendMode.Difference);
        }

        if (fill && (replacement ?? Dc.Brush.CreatePaint(Canvas, Dc)) is { } brush)
        {
            Canvas.Fill(device, rule, brush);
        }

        if (stroke)
        {
            Stroke(device, replacement, hasMiters);
        }

        if (rop == Not)
        {
            Canvas.EndBlend();
        }
    }

    private void Stroke(Path device, Paint? replacement, bool hasMiters)
    {
        GdiPen pen = Dc.Pen;
        StrokeStyle style = CreateStroke(pen, out bool isGeometric, out bool isUniform);
        style = hasMiters && isGeometric ? new StrokeStyle(style.Width) : style;
        Paint paint = replacement ?? pen.Brush?.CreatePaint(Canvas, Dc) ?? MetafileCanvas.Solid(Dc.Palette.Resolve(pen.Color));
        if (!isGeometric)
        {
            if (Dc.IsOpaque && style.DashArray.Length > 0 && replacement is null)
            {
                Canvas.Stroke(device, StrokeStyle.Hairline, MetafileCanvas.Solid(Dc.Palette.Resolve(Dc.BackgroundColor)));
            }

            Canvas.Stroke(device, style, paint);
        }
        else if (isUniform)
        {
            Canvas.Stroke(device, style, paint);
        }
        else
        {
            Canvas.Stroke(device, style, paint, LogicalToDevice);
        }
    }
}
