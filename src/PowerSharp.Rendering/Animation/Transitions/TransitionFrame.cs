// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Animation.Formulas;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Which of the two pages of a transition is meant.</summary>
internal enum TransitionPage
{
    /// <summary>The page that leaves.</summary>
    Outgoing,

    /// <summary>The page that comes.</summary>
    Incoming,
}

/// <summary>
/// A frame that a transition draws on. The algorithms are written for one direction, a motion to the left; <see cref="Turn(SideDirection)"/> turns or mirrors the space of the frame for the others, and the pages in it stay upright.
/// </summary>
internal sealed class TransitionFrame
{
    private readonly SubListId?[] _pages = new SubListId?[2];
    private readonly SubListId?[] _contents = new SubListId?[2];
    private readonly DisplayList[] _sources;
    private readonly Path _page;
    private readonly SizeF _size;
    private Matrix3x2 _view = Matrix3x2.Identity;
    private Matrix3x2 _hung = Matrix3x2.Identity;

    internal TransitionFrame(DisplayList outgoing, DisplayList incoming, TransitionKind kind, TransitionOptions options, double progress, SeededRandom random)
    {
        _sources = [outgoing, incoming];
        _size = incoming.PageSize;
        _page = Rectangle(0, 0, _size.Width, _size.Height);
        Width = _size.Width;
        Height = _size.Height;
        Options = options;
        Time = progress;
        Progress = TransitionEasing.Ease(kind, progress);
        Random = random;
        bool isOpaque = outgoing.Background is not null || incoming.Background is not null;
        Builder = new DisplayListBuilder(_size, incoming.Info, isOpaque ? Black : null);
        Builder.PushClip(Builder.AddPath(_page));
    }

    internal static ColorF Black { get; } = new(0, 0, 0, 1);

    internal static ColorF White { get; } = new(1, 1, 1, 1);

    internal DisplayListBuilder Builder { get; }

    /// <summary>Gets the width of the space of the frame, which is the height of the page while the space is turned.</summary>
    internal float Width { get; private set; }

    /// <summary>Gets the height of the space of the frame.</summary>
    internal float Height { get; private set; }

    internal Vector2 Center => new(Width / 2, Height / 2);

    internal TransitionOptions Options { get; }

    /// <summary>Gets the part of the time that has gone, more than 0 and less than 1.</summary>
    internal double Time { get; }

    /// <summary>Gets the eased progress.</summary>
    internal double Progress { get; }

    internal SeededRandom Random { get; }

    /// <summary>Makes a closed rectangle.</summary>
    internal static Path Rectangle(double left, double top, double right, double bottom)
    {
        return new PathBuilder().MoveTo(new((float)left, (float)top)).LineTo(new((float)right, (float)top)).LineTo(new((float)right, (float)bottom)).LineTo(new((float)left, (float)bottom)).Close().ToPath();
    }

    /// <summary>Makes a closed polygon.</summary>
    internal static Path Polygon(ReadOnlySpan<Vector2> points)
    {
        var builder = new PathBuilder();
        AddPolygon(builder, points);
        return builder.ToPath();
    }

    /// <summary>Adds a closed polygon to a path.</summary>
    internal static void AddPolygon(PathBuilder builder, ReadOnlySpan<Vector2> points)
    {
        _ = builder.MoveTo(points[0]);
        foreach (Vector2 point in points[1..])
        {
            _ = builder.LineTo(point);
        }

        _ = builder.Close();
    }

    /// <summary>Turns the space so that what goes to the left goes in another direction. It is called at most once, before anything is drawn.</summary>
    /// <param name="direction">The direction.</param>
    internal void Turn(SideDirection direction)
    {
        Matrix3x2 view = Matrix3x2.Identity;
        if (direction is SideDirection.Up or SideDirection.Down)
        {
            (Width, Height) = (Height, Width);
            view = new Matrix3x2(0, 1, 1, 0, 0, 0);
        }

        if (direction is SideDirection.Right or SideDirection.Down)
        {
            view = new Matrix3x2(-1, 0, 0, 1, Width, 0) * view;
        }

        SetView(view);
    }

    /// <summary>Turns the space for a direction to the left or right.</summary>
    internal void Turn(LeftRightDirection direction)
    {
        Turn(direction == LeftRightDirection.Right ? SideDirection.Right : SideDirection.Left);
    }

    /// <summary>Mirrors the space.</summary>
    /// <param name="horizontally">Whether left and right change places.</param>
    /// <param name="vertically">Whether top and bottom do.</param>
    internal void Mirror(bool horizontally, bool vertically)
    {
        SetView(new Matrix3x2(horizontally ? -1 : 1, 0, 0, vertically ? -1 : 1, horizontally ? Width : 0, vertically ? Height : 0));
    }

    /// <summary>Moves everything that is drawn until the scope ends. A frame has at most one such scope at a time.</summary>
    internal BuilderScope Hang(Matrix3x2 place)
    {
        _hung = place;
        return Builder.Transform(place);
    }

    /// <summary>Tells whether something of a path lies in the frame, or in a part of it, so that it needs to be drawn.</summary>
    /// <param name="path">The path.</param>
    /// <param name="place">Where it goes.</param>
    /// <param name="part">The bounds of the part, or <see langword="null"/> for the whole frame.</param>
    internal bool IsSeen(Path path, Matrix3x2 place, RectangleF? part = null)
    {
        RectangleF bounds = PathTransform.Transform(path, place * _hung).Bounds;
        RectangleF seen = part ?? new RectangleF(0, 0, Width, Height);
        return bounds.Right > seen.X && bounds.X < seen.Right && bounds.Bottom > seen.Y && bounds.Y < seen.Bottom;
    }

    /// <summary>Draws a page with its background.</summary>
    /// <param name="page">The page.</param>
    /// <param name="place">Where it goes in the space of the frame; the identity is its place.</param>
    /// <param name="opacity">The opacity of the page as a whole.</param>
    /// <param name="shade">How much black lies on it.</param>
    internal void Draw(TransitionPage page, Matrix3x2? place = null, double opacity = 1, double shade = 0)
    {
        DrawList(GetPage(page), place, opacity, shade);
    }

    /// <summary>Draws what is on a page without the color of its background.</summary>
    internal void DrawContent(TransitionPage page, Matrix3x2? place = null, double opacity = 1, double shade = 0)
    {
        DrawList(GetContent(page), place, opacity, shade);
    }

    /// <summary>Draws a part of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="region">The part in the space of the frame.</param>
    /// <param name="place">Where the page goes.</param>
    /// <param name="opacity">Its opacity.</param>
    /// <param name="shade">How much black lies on it.</param>
    internal void DrawIn(TransitionPage page, Path region, Matrix3x2? place = null, double opacity = 1, double shade = 0)
    {
        if (region.IsEmpty)
        {
            return;
        }

        using BuilderScope clip = Builder.Clip(Builder.AddPath(region), FillRule.EvenOdd);
        Draw(page, place, opacity, shade);
    }

    /// <summary>Draws a page through a soft mask.</summary>
    /// <param name="page">The page.</param>
    /// <param name="paint">Paints the mask in the space of the page; its alpha is what is seen.</param>
    internal void DrawMasked(TransitionPage page, Action<DisplayListBuilder> paint)
    {
        DisplayListBuilder mask = Builder.BeginSubList();
        paint(mask);
        Builder.PushLayer(new LayerParams(1, isolated: true, mask: SoftMask.CreateAlpha(mask.EndSubList())));
        Draw(page);
        Builder.PopLayer();
    }

    /// <summary>Draws the page that comes in a region over the page that leaves.</summary>
    /// <param name="region">The region, filled by the even-odd rule.</param>
    internal void Reveal(Path region)
    {
        Draw(TransitionPage.Outgoing);
        if (!region.IsEmpty)
        {
            // The page is drawn as a whole before it is cut, so that the edges of the region are blended once and not with every object on the page.
            using BuilderScope clip = Builder.Clip(Builder.AddPath(region), FillRule.EvenOdd);
            Builder.PushLayer(new LayerParams(1, isolated: true));
            Draw(TransitionPage.Incoming);
            Builder.PopLayer();
        }
    }

    /// <summary>Fills a region, or the whole page.</summary>
    internal void Fill(ColorF color, double opacity = 1, Path? region = null)
    {
        double alpha = Math.Clamp(opacity, 0, 1) * color.A;
        if (alpha > 0)
        {
            Path area = region ?? Rectangle(0, 0, Width, Height);
            Builder.FillPath(Builder.AddPath(area), Builder.AddPaint(new SolidPaint(new ColorF(color.R, color.G, color.B, (float)alpha))));
        }
    }

    /// <summary>Fills the page with a color between the background colors of the pages, for kinds that move the contents only. A background that is no color goes with the contents.</summary>
    internal void FillBackground()
    {
        ColorF? from = _sources[0].Background;
        ColorF? to = _sources[1].Background;
        if ((from ?? to) is { } start && (to ?? from) is { } end)
        {
            float q = (float)Progress;
            Fill(new ColorF(start.R + ((end.R - start.R) * q), start.G + ((end.G - start.G) * q), start.B + ((end.B - start.B) * q), start.A + ((end.A - start.A) * q)));
        }
    }

    internal DisplayList Build()
    {
        Builder.CloseScopesTo(0);
        return Builder.Build();
    }

    /// <summary>Records a page once: its commands, cut off at its edges, and the color of its background when it is asked for.</summary>
    internal SubListId GetPage(TransitionPage page)
    {
        return _pages[(int)page] ??= Record(page, withBackground: true);
    }

    internal SubListId GetContent(TransitionPage page)
    {
        return _contents[(int)page] ??= Record(page, withBackground: false);
    }

    /// <summary>Draws a sub-list of the size of the page.</summary>
    internal void DrawList(SubListId list, Matrix3x2? place, double opacity, double shade)
    {
        if (!(opacity > 0))
        {
            return;
        }

        using BuilderScope transform = Builder.Transform(place ?? Matrix3x2.Identity);
        bool isLayer = opacity < 1;
        if (isLayer)
        {
            Builder.PushLayer(new LayerParams((float)opacity, isolated: true));
        }

        // The view is its own inverse or that of its other half, so the page stays upright in the turned space.
        _ = Matrix3x2.Invert(_view, out Matrix3x2 upright);
        Builder.DrawList(list, upright);
        Fill(Black, shade);
        if (isLayer)
        {
            Builder.PopLayer();
        }
    }

    private void SetView(Matrix3x2 view)
    {
        if (!view.IsIdentity)
        {
            _view = view;
            Builder.PushTransform(view);
        }
    }

    private SubListId Record(TransitionPage page, bool withBackground)
    {
        DisplayList source = _sources[(int)page];
        SubListId content = Builder.ImportSubList(source);
        DisplayListBuilder list = Builder.BeginSubList();
        list.PushClip(list.AddPath(_page));
        if (withBackground && source.Background is { } color)
        {
            list.FillPath(list.AddPath(_page), list.AddPaint(new SolidPaint(color)));
        }

        // Pages of two sizes do not occur in one presentation; a caller that has them gets both filled.
        SizeF own = source.PageSize;
        Matrix3x2? fit = own == _size || !(own.Width > 0 && own.Height > 0) ? null : Matrix3x2.CreateScale(_size.Width / own.Width, _size.Height / own.Height);
        list.DrawList(content, fit);
        list.PopClip();
        return list.EndSubList();
    }
}
