// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Layers;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Text;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>One element of the image with what it draws, read from the display list whose element scopes mark the elements.</summary>
internal sealed class SvgNode(string name, int start, int[] open)
{
    internal string Name { get; } = name;

    // The indices of the commands of the element scope.
    internal int Start { get; } = start;

    internal int End { get; set; }

    // The push commands that are open where the element starts.
    internal int[] Open { get; } = open;

    // Child elements (SvgNode) and drawing commands (SvgDraw), in paint order.
    internal List<object> Items { get; } = [];

    // Shapes cannot express the element: it becomes a picture.
    internal bool Raster { get; set; }
}

/// <summary>A drawing command with the transform to page pixels and the opacity of the layers around it.</summary>
internal readonly record struct SvgDraw(int Index, Matrix3x2 Transform, float Opacity, RectangleF? Clip);

/// <summary>Reads the display list of an SVG image and writes shapes for it.</summary>
internal sealed class SvgToShapes
{
    private const double EmuPerPixel = Length.EmuPerInch / 96.0;
    private const int MaxDraws = 5000;
    private const int MaxPictures = 100;
    private const int MaxRasterSide = 4096;

    private readonly DisplayList _list;
    private readonly SvgToShapesOptions _options;
    private readonly CancellationToken _cancellation;
    private readonly Dictionary<int, int> _popOfPush = [];
    private readonly double _x;
    private readonly double _y;
    private readonly double _scaleX;
    private readonly double _scaleY;
    private Presentation _presentation = null!;

    private SvgToShapes(DisplayList list, Rect2D bounds, SvgToShapesOptions options, CancellationToken cancellationToken)
    {
        _list = list;
        _options = options;
        _cancellation = cancellationToken;
        _x = bounds.X.Emu;
        _y = bounds.Y.Emu;
        _scaleX = bounds.Width.Emu / (double)list.PageSize.Width;
        _scaleY = bounds.Height.Emu / (double)list.PageSize.Height;
    }

    internal static GroupShape Convert(SvgImage svg, ShapeCollection shapes, Rect2D bounds, SvgToShapesOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(svg);
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.RasterScale, 0.5);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.RasterScale, 8);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bounds.Width.Emu, nameof(bounds));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bounds.Height.Emu, nameof(bounds));

        DisplayList list = Interpret(svg.Data, options, cancellationToken);
        var converter = new SvgToShapes(list, bounds, options, cancellationToken);
        SvgNode root = converter.Read(out int draws, out int pictures);
        root.Raster |= draws > MaxDraws || pictures > MaxPictures;

        var group = new GroupShape();
        shapes.Add(group);
        converter._presentation = group.Presentation ?? throw new ArgumentException("The shapes belong to no presentation.", nameof(shapes));
        converter.Write(root, group.Shapes);
        Frame(group);
        group.Name = "SVG";
        return group;
    }

    // The display list in pixels of the intrinsic size, with an element scope around every element.
    private static DisplayList Interpret(ReadOnlyMemory<byte> data, SvgToShapesOptions options, CancellationToken cancellationToken)
    {
        var document = SvgDocument.Load(data.Span, new SvgLoadOptions(), cancellationToken);
        (double width, double height) = SvgImageElement.GetIntrinsicSize(document);
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        var builder = new DisplayListBuilder(new SizeF((float)width, (float)height), diagnostics: reporter);
        var tree = new SvgRenderTree(
            document,
            new SvgRenderOptions
            {
                MarkElements = true,
                PaintServers = new SvgPaintServers(),
                Markers = new SvgMarkers(),
                Text = new SvgTextSource(new SvgFontTextShaper(options.Fonts ?? PowerSharpTextDefaults.FontProvider)),
                Filters = new SvgFilterSettings(),
            },
            reporter,
            cancellationToken);
        tree.Render(builder, width, height);
        return builder.Build();
    }

    // The group takes the frame of its children, and its child space is the space of the page, so that every child stays where it was put.
    private static void Frame(GroupShape group)
    {
        long left = long.MaxValue;
        long top = long.MaxValue;
        long right = long.MinValue;
        long bottom = long.MinValue;
        foreach (Shape child in group.Shapes)
        {
            Point2D at;
            Size2D size;
            if (child is GroupShape nested && nested.Transform is { Offset: { } offset, Extent: { } extent })
            {
                (at, size) = (offset, extent);
            }
            else if (child.Transform is { Offset: { } own, Extent: { } frame })
            {
                (at, size) = (own, frame);
            }
            else
            {
                continue;
            }

            left = Math.Min(left, at.X.Emu);
            top = Math.Min(top, at.Y.Emu);
            right = Math.Max(right, at.X.Emu + size.Width.Emu);
            bottom = Math.Max(bottom, at.Y.Emu + size.Height.Emu);
        }

        if (left > right)
        {
            return;
        }

        var position = new Point2D(new Length(left), new Length(top));
        var area = new Size2D(new Length(right - left), new Length(bottom - top));
        group.Transform = new DeclaredGroupTransform(position, area, position, area, null, null, null);
    }

    private SvgNode Read(out int draws, out int pictures)
    {
        var root = new SvgNode("svg", 0, []) { End = _list.CommandCount - 1 };
        var nodes = new Stack<SvgNode>([root]);
        var scopes = new Stack<(int Push, Matrix3x2 Transform, float Opacity, RectangleF? Clip)>();
        Matrix3x2 transform = Matrix3x2.Identity;
        float opacity = 1;
        RectangleF? clip = null;
        draws = 0;
        pictures = 0;
        CommandPayloads payloads = _list.Payloads;
        ReadOnlySpan<Command> commands = _list.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            Command command = commands[i];
            SvgNode node = nodes.Peek();
            switch (command.Opcode)
            {
                case Opcode.BeginElement:
                    int[] open = new int[scopes.Count];
                    int at = scopes.Count;
                    foreach ((int push, _, _, _) in scopes)
                    {
                        open[--at] = push;
                    }

                    var child = new SvgNode(command.AsBeginElement(payloads).ElementRef, i, open);
                    node.Items.Add(child);
                    nodes.Push(child);
                    break;
                case Opcode.EndElement:
                    nodes.Pop().End = i;
                    break;
                case Opcode.PushTransform:
                    scopes.Push((i, transform, opacity, clip));
                    transform = command.AsPushTransform(payloads).Transform * transform;
                    break;
                case Opcode.PushClip:
                    scopes.Push((i, transform, opacity, clip));
                    if (Rectangle(_list.Resources.Paths[command.AsPushClip().Path], transform) is { } area)
                    {
                        clip = clip is { } outer ? RectangleF.Intersect(outer, area) : area;
                    }
                    else
                    {
                        node.Raster = true;
                    }

                    break;
                case Opcode.PushClipGlyphs:
                    scopes.Push((i, transform, opacity, clip));
                    node.Raster = true;
                    break;
                case Opcode.PushLayer:
                    scopes.Push((i, transform, opacity, clip));
                    LayerParams layer = command.AsPushLayer(payloads).Parameters;
                    if (layer.Blend != BlendMode.Normal || layer.Mask is not null || layer.Effects is not null || layer.ClipPathId is not null || layer.Composite != CompositeOperator.SourceOver)
                    {
                        node.Raster = true;
                    }

                    opacity *= layer.Opacity;
                    break;
                case Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer:
                    (int pushed, transform, opacity, clip) = scopes.Pop();
                    _popOfPush[pushed] = i;
                    break;
                case Opcode.FillPath or Opcode.StrokePath or Opcode.DrawGlyphRun:
                    draws++;
                    var draw = new SvgDraw(i, transform, opacity, clip);
                    node.Items.Add(draw);
                    node.Raster |= !Expressible(draw);
                    break;
                case Opcode.DrawImage or Opcode.DrawList:
                    node.Items.Add(new SvgDraw(i, transform, opacity, clip));
                    node.Raster = true;
                    break;
                default:
                    break;
            }
        }

        foreach (object item in Flatten(root))
        {
            pictures += item is SvgNode { Raster: true } ? 1 : 0;
        }

        return root;
    }

    private static IEnumerable<SvgNode> Flatten(SvgNode root)
    {
        var pending = new Stack<SvgNode>([root]);
        while (pending.TryPop(out SvgNode? node))
        {
            yield return node;
            if (!node.Raster)
            {
                foreach (object item in node.Items)
                {
                    if (item is SvgNode child)
                    {
                        pending.Push(child);
                    }
                }
            }
        }
    }

    // The rectangle a path covers in page pixels, or null when it is not an upright rectangle.
    private static RectangleF? Rectangle(Graphics.Paths.Path path, Matrix3x2 transform)
    {
        if (transform.M12 != 0 || transform.M21 != 0 || path.SubpathCount != 1)
        {
            return null;
        }

        RectangleF box = path.Bounds;
        foreach (Graphics.Paths.Subpath subpath in path.EnumerateSubpaths())
        {
            foreach (Graphics.Paths.PathVerb verb in subpath.Verbs)
            {
                if (verb is Graphics.Paths.PathVerb.CubicTo or Graphics.Paths.PathVerb.QuadTo)
                {
                    return null;
                }
            }

            foreach (Vector2 point in subpath.Points)
            {
                if ((point.X != box.Left && point.X != box.Right) || (point.Y != box.Top && point.Y != box.Bottom))
                {
                    return null;
                }
            }
        }

        var a = Vector2.Transform(new Vector2(box.Left, box.Top), transform);
        var b = Vector2.Transform(new Vector2(box.Right, box.Bottom), transform);
        return new RectangleF(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    private bool Expressible(in SvgDraw draw)
    {
        Command command = _list.Commands[draw.Index];
        CommandPayloads payloads = _list.Payloads;
        if (command.Opcode == Opcode.FillPath)
        {
            FillPathView fill = command.AsFillPath();
            GeometryMapper geometry = Geometry(_list.Resources.Paths[fill.Path], draw.Transform);
            return Inside(geometry.Frame, 0, draw.Clip) && PaintMapper.Fill(_list.Resources.Paints[fill.Paint], PaintSpace(draw.Transform), geometry.Frame, 1) is not null;
        }

        if (command.Opcode == Opcode.StrokePath)
        {
            StrokePathView stroke = command.AsStrokePath();
            GeometryMapper geometry = Geometry(_list.Resources.Paths[stroke.Path], draw.Transform);
            float reach = _list.Resources.Strokes[stroke.Stroke].Width / 2 * Scale(draw.Transform);
            return Inside(geometry.Frame, reach, draw.Clip) && PaintMapper.Fill(_list.Resources.Paints[stroke.Paint], PaintSpace(draw.Transform), geometry.Frame, 1) is not null;
        }

        DrawGlyphRunView glyphs = command.AsDrawGlyphRun(payloads);
        var run = (Graphics.Text.GlyphRun)_list.Resources.GlyphRuns[glyphs.GlyphRun];
        PaintId? paint = glyphs.FillPaint ?? glyphs.StrokePaint;
        TextMapper text = Text(run, draw.Transform);
        return Inside(text.Frame, 0, draw.Clip)
            && (paint is not { } id || PaintMapper.Fill(_list.Resources.Paints[id], PaintSpace(draw.Transform), text.Frame, 1) is not null);
    }

    // Whether what is drawn in a frame, grown by half a stroke in page pixels, lies inside the clip, which then changes nothing.
    private bool Inside(Rect2D frame, float reach, RectangleF? clip)
    {
        if (clip is not { } area)
        {
            return true;
        }

        const float Slack = 0.75f;
        double left = ((frame.X.Emu - _x) / _scaleX) - reach;
        double top = ((frame.Y.Emu - _y) / _scaleY) - reach;
        double right = ((frame.X.Emu + frame.Width.Emu - _x) / _scaleX) + reach;
        double bottom = ((frame.Y.Emu + frame.Height.Emu - _y) / _scaleY) + reach;
        return left >= area.Left - Slack && top >= area.Top - Slack && right <= area.Right + Slack && bottom <= area.Bottom + Slack;
    }

    // From page pixels to EMU on the slide.
    private Matrix3x2 PaintSpace(Matrix3x2 transform)
    {
        return transform * Matrix3x2.CreateScale((float)_scaleX, (float)_scaleY) * Matrix3x2.CreateTranslation((float)_x, (float)_y);
    }

    private static float Scale(Matrix3x2 transform)
    {
        return MathF.Sqrt(MathF.Abs(transform.GetDeterminant()));
    }

    private GeometryMapper Geometry(Graphics.Paths.Path path, Matrix3x2 transform)
    {
        return new GeometryMapper(path, transform, _x, _y, _scaleX, _scaleY);
    }

    private TextMapper Text(Graphics.Text.GlyphRun run, Matrix3x2 transform)
    {
        return new TextMapper(run, transform, _x, _y, _scaleX, _scaleY);
    }

    private void Write(SvgNode node, ShapeCollection target)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (node.Raster)
        {
            RasterFallbackPieces.Add(_presentation, _list, node, _popOfPush, target, PaintSpace(Matrix3x2.Identity), _options.RasterScale * _scaleX / EmuPerPixel, _options.RasterScale * _scaleY / EmuPerPixel, _cancellation);
            return;
        }

        for (int i = 0; i < node.Items.Count; i++)
        {
            if (node.Items[i] is SvgNode child)
            {
                WriteChild(child, target);
                continue;
            }

            var draw = (SvgDraw)node.Items[i];
            Command command = _list.Commands[draw.Index];
            CommandPayloads payloads = _list.Payloads;
            if (command.Opcode == Opcode.DrawGlyphRun)
            {
                WriteText(draw, target);
                continue;
            }

            SvgDraw? outline = null;
            Graphics.Paths.Path path;
            PaintId? paint = null;
            if (command.Opcode == Opcode.FillPath)
            {
                FillPathView fill = command.AsFillPath();
                path = _list.Resources.Paths[fill.Path];
                paint = fill.Paint;

                // The fill and the stroke of one path are one shape.
                if (i + 1 < node.Items.Count && node.Items[i + 1] is SvgDraw next && IsOutline(draw, next))
                {
                    outline = next;
                    i++;
                }
            }
            else
            {
                path = _list.Resources.Paths[command.AsStrokePath().Path];
                outline = draw;
            }

            GeometryMapper geometry = Geometry(path, draw.Transform);
            if (geometry.IsEmpty)
            {
                continue;
            }

            AutoShape shape = geometry.AddTo(target, paint is not null, outline is not null);
            shape.Format.Fill = paint is { } id
                ? PaintMapper.Fill(_list.Resources.Paints[id], PaintSpace(draw.Transform), geometry.Frame, draw.Opacity)
                : new Formatting.NoFill();
            if (outline is { } line)
            {
                StrokePathView stroke = _list.Commands[line.Index].AsStrokePath();
                shape.Format.Line = PaintMapper.Line(
                    _list.Resources.Strokes[stroke.Stroke],
                    PaintMapper.Fill(_list.Resources.Paints[stroke.Paint], PaintSpace(line.Transform), geometry.Frame, line.Opacity)!,
                    Scale(line.Transform) * Math.Sqrt(_scaleX * _scaleY));
            }
            else
            {
                shape.Format.Line = new Formatting.LineProperties { Fill = new Formatting.NoFill() };
            }
        }
    }

    // A group element becomes a group; another element becomes one only when it draws more than one shape, as a shape with markers does. A group
    // is made only for what will not be empty: a group that loses its last shape leaves its parent.
    private void WriteChild(SvgNode child, ShapeCollection target)
    {
        if (child.Raster || !Draws(child) || (child.Name is not ("g" or "a") && IsOneShape(child)))
        {
            Write(child, target);
            return;
        }

        var group = new GroupShape();
        target.Add(group);
        Write(child, group.Shapes);
        if (group.Shapes.Count == 0)
        {
            _ = target.Remove(group);
        }
        else
        {
            Frame(group);
        }
    }

    private static bool Draws(SvgNode node)
    {
        return Flatten(node).Any(static each => each.Raster || each.Items.Any(static item => item is SvgDraw));
    }

    private bool IsOneShape(SvgNode node)
    {
        return node.Items.Count switch
        {
            0 => true,
            1 => node.Items[0] is SvgDraw || (node.Items[0] is SvgNode only && IsOneShape(only) && only.Name is not ("g" or "a")),
            2 => node.Items[0] is SvgDraw first && node.Items[1] is SvgDraw second && IsOutline(first, second),
            _ => false,
        };
    }

    // Whether the second draw strokes the path that the first fills.
    private bool IsOutline(in SvgDraw fill, in SvgDraw stroke)
    {
        Command first = _list.Commands[fill.Index];
        Command second = _list.Commands[stroke.Index];
        return first.Opcode == Opcode.FillPath && second.Opcode == Opcode.StrokePath && fill.Transform == stroke.Transform
            && ReferenceEquals(_list.Resources.Paths[first.AsFillPath().Path], _list.Resources.Paths[second.AsStrokePath().Path]);
    }

    private void WriteText(in SvgDraw draw, ShapeCollection target)
    {
        DrawGlyphRunView view = _list.Commands[draw.Index].AsDrawGlyphRun(_list.Payloads);
        var run = (Graphics.Text.GlyphRun)_list.Resources.GlyphRuns[view.GlyphRun];
        TextMapper text = Text(run, draw.Transform);
        PaintId? paint = view.FillPaint ?? view.StrokePaint;
        if (paint is not { } id || run.GlyphCount == 0)
        {
            return;
        }

        Formatting.Fill fill = PaintMapper.Fill(_list.Resources.Paints[id], PaintSpace(draw.Transform), text.Frame, draw.Opacity)!;

        // A text box holds upright, filled text of one color; anything else keeps its look as outlines.
        if (!_options.TextAsShapes && text.IsUpright && view.FillPaint is not null && view.StrokePaint is null && fill is Formatting.SolidFill)
        {
            text.AddTextBox(target, fill);
            return;
        }

        Graphics.Paths.Path outline = text.Outline();
        if (outline.SubpathCount == 0)
        {
            return;
        }

        GeometryMapper geometry = Geometry(outline, draw.Transform);
        AutoShape shape = geometry.AddTo(target, view.FillPaint is not null, view.StrokePaint is not null);
        shape.Format.Fill = view.FillPaint is null ? new Formatting.NoFill() : fill;
        shape.Format.Line = view.Stroke is { } stroke && view.StrokePaint is { } strokePaint
            ? PaintMapper.Line(
                _list.Resources.Strokes[stroke],
                PaintMapper.Fill(_list.Resources.Paints[strokePaint], PaintSpace(draw.Transform), geometry.Frame, draw.Opacity)!,
                Scale(draw.Transform) * Math.Sqrt(_scaleX * _scaleY))
            : new Formatting.LineProperties { Fill = new Formatting.NoFill() };
    }
}
