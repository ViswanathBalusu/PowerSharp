// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Creates the paints of <c>pattern</c> elements (spec 14 section 6.9.7, FR-IMG-512): the content of the pattern is rendered once into a
/// tile sub-list, and a <see cref="PatternPaint"/> repeats it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Attributes</b> take the first value along the <c>href</c> chain (<see cref="SvgHrefChain"/>), and the content comes from the first
/// element of the chain that has a child element. The tile is the rectangle <c>x</c>, <c>y</c>, <c>width</c>, <c>height</c> in the
/// pattern space, which <c>patternUnits</c> places (<c>objectBoundingBox</c>, the default: fractions of the bounding box of the shape's
/// geometry; or <c>userSpaceOnUse</c>) and <c>patternTransform</c> maps to the user space of the shape. A tile without width or height, a
/// bounding box without width or height where one is needed, and a transform that cannot be inverted make the paint <c>none</c>.
/// </para>
/// <para>
/// <b>Content.</b> The content is drawn in tile space with its origin at the tile's corner (<c>x</c>, <c>y</c>). A <c>viewBox</c> maps to the
/// tile as for <c>symbol</c> with its <c>preserveAspectRatio</c> and takes precedence; without one, <c>patternContentUnits</c> is
/// <c>userSpaceOnUse</c> (the default; the content is in user units) or <c>objectBoundingBox</c> (the content is scaled by the width
/// and height of the bounding box, which then must have an area). The elements inherit from the ancestors of the pattern, not from the
/// shape. The sub-list is clipped to the tile unless the pattern's <c>overflow</c> is <c>visible</c> or <c>auto</c>, and is wrapped in
/// a layer when the paint carries an opacity below 1. Percentages in the content refer to the size of the <c>viewBox</c>, or without one
/// to the viewport of the shape.
/// </para>
/// <para>
/// <b>Cycles and cost.</b> A pattern whose content (directly or through other patterns) paints with the pattern itself is a reference
/// cycle: the paint that closes it is <c>none</c> and PS1411 is reported. The nesting of patterns is bounded by <c>MaxSvgDepth</c>
/// (PS1416). A tile that was rendered is reused for every shape that needs the same one, so that a pattern costs its content once.
/// </para>
/// </remarks>
internal sealed class SvgPatterns
{
    private readonly List<SvgElement> _active = [];
    private readonly Dictionary<TileKey, SubListId> _tiles = [];

    /// <summary>Creates the paint of a pattern for a fill or a stroke.</summary>
    /// <param name="request">The request.</param>
    /// <param name="host">The host of the interpretation.</param>
    /// <param name="paint">The paint, or <see langword="null"/> when the pattern paints nothing.</param>
    /// <returns><see langword="true"/>: the pattern is handled, also when it paints nothing.</returns>
    internal bool TryCreate(in SvgPaintServerRequest request, ISvgPaintServerHost host, out Paint? paint)
    {
        paint = null;
        SvgElement server = request.Server;
        List<SvgElement> chain = SvgHrefChain.Resolve(host.Document, server, host.Limits, host.Reporter);
        if (SvgHrefChain.GetFirstWithChildren(chain, null) is not { } content)
        {
            return true;
        }

        bool tileInBoundingBox = !string.Equals(SvgHrefChain.GetAttribute(chain, "patternUnits")?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        bool contentInBoundingBox = string.Equals(SvgHrefChain.GetAttribute(chain, "patternContentUnits")?.Trim(), "objectBoundingBox", StringComparison.Ordinal);
        SvgViewBox? viewBox = SvgHrefChain.GetAttribute(chain, "viewBox") is { } viewBoxText && SvgViewBox.TryParse(viewBoxText, out SvgViewBox parsedBox) ? parsedBox : null;
        SvgAspectRatio aspect = SvgHrefChain.GetAttribute(chain, "preserveAspectRatio") is { } aspectText && SvgAspectRatio.TryParse(aspectText, out SvgAspectRatio parsedAspect)
            ? parsedAspect
            : SvgAspectRatio.Default;
        RectangleF box = request.Geometry.Bounds;
        bool needsBox = tileInBoundingBox || (contentInBoundingBox && viewBox is null);
        if (needsBox && !SvgGradients.IsUsableBox(box))
        {
            return true;
        }

        SvgStyle serverStyle = host.Cascade.GetStyle(server);
        var context = SvgLengthContext.ForElement(serverStyle, request.Context.ViewportWidth, request.Context.ViewportHeight);
        double x = SvgPaintServers.ReadLength(SvgHrefChain.GetAttribute(chain, "x"), default, SvgLengthAxis.X, tileInBoundingBox, context);
        double y = SvgPaintServers.ReadLength(SvgHrefChain.GetAttribute(chain, "y"), default, SvgLengthAxis.Y, tileInBoundingBox, context);
        double width = SvgPaintServers.ReadLength(SvgHrefChain.GetAttribute(chain, "width"), default, SvgLengthAxis.X, tileInBoundingBox, context);
        double height = SvgPaintServers.ReadLength(SvgHrefChain.GetAttribute(chain, "height"), default, SvgLengthAxis.Y, tileInBoundingBox, context);
        if (tileInBoundingBox)
        {
            x = box.X + (x * box.Width);
            y = box.Y + (y * box.Height);
            width *= box.Width;
            height *= box.Height;
        }

        if (!(width > 0.0 && height > 0.0) || !IsFloat(x) || !IsFloat(y) || !IsFloat(width) || !IsFloat(height))
        {
            return true;
        }

        Matrix3x2 patternTransform = Matrix3x2.Identity;
        if (SvgHrefChain.GetAttribute(chain, "patternTransform") is { } transformText)
        {
            if (SvgTransformList.TryParse(transformText, out Matrix3x2 parsed))
            {
                patternTransform = parsed;
            }
            else
            {
                SvgPaintServers.ReportIgnored(host.Reporter, "patternTransform");
            }
        }

        var tileToSpace = Matrix3x2.Multiply(patternTransform, request.SpaceTransform);
        if (!SvgPaintServers.IsInvertible(tileToSpace))
        {
            return true;
        }

        // The content: viewBox, else the bounding box scale, else user units; then the translation to the corner of the tile.
        Matrix3x2 contentTransform = Matrix3x2.Identity;
        double contentWidth = context.ViewportWidth;
        double contentHeight = context.ViewportHeight;
        if (viewBox is { } view)
        {
            var viewport = SvgViewport.Create(0.0, 0.0, width, height, view, aspect, clips: false);
            if (!viewport.IsRenderable)
            {
                return true;
            }

            contentTransform = viewport.Transform;
            contentWidth = viewport.UserWidth;
            contentHeight = viewport.UserHeight;
        }
        else if (contentInBoundingBox)
        {
            contentTransform = Matrix3x2.CreateScale(box.Width, box.Height);
        }

        contentTransform = Matrix3x2.Multiply(contentTransform, Matrix3x2.CreateTranslation((float)x, (float)y));
        if (!SvgPaintServers.IsInvertible(contentTransform))
        {
            return true;
        }

        bool clips = SvgViewport.ClipsOverflow(serverStyle.GetValue(CssProperty.Overflow));
        var tile = new RectangleF((float)x, (float)y, (float)width, (float)height);
        if (!TryGetTile(request, host, content, tile, contentTransform, contentWidth, contentHeight, clips, out SubListId subList))
        {
            return true;
        }

        paint = PatternPaint.FromSubList(subList, tile, tileToSpace.IsIdentity ? null : tileToSpace);
        return true;
    }

    private bool TryGetTile(in SvgPaintServerRequest request, ISvgPaintServerHost host, SvgElement content, RectangleF tile, Matrix3x2 contentTransform, double contentWidth, double contentHeight, bool clips, out SubListId subList)
    {
        subList = default;
        var key = new TileKey(request.Builder, content, tile, contentTransform, request.Opacity, clips, contentWidth, contentHeight);
        if (_tiles.TryGetValue(key, out subList))
        {
            return true;
        }

        if (_active.Contains(content))
        {
            // The content paints with the pattern that it belongs to: the paint that closes the cycle is none.
            SvgPaintServers.ReportCycle(host.Reporter, "pattern " + (content.Id ?? content.Name));
            return false;
        }

        if (_active.Count >= host.Limits.MaxDepth)
        {
            host.Limits.Exceeded(SvgLimits.DepthId, host.Limits.MaxDepth, (long)_active.Count + 1, SvgPaintServers.Location);
            return false;
        }

        DisplayListBuilder builder = request.Builder.BeginSubList();
        int layers = 0;
        int clipsOpened = 0;
        if (request.Opacity < 1f)
        {
            builder.PushLayer(new LayerParams(request.Opacity, BlendMode.Normal, isolated: true));
            layers++;
        }

        if (clips)
        {
            builder.PushClip(builder.AddPath(CreateRectangle(tile)));
            clipsOpened++;
        }

        bool transformed = !contentTransform.IsIdentity;
        if (transformed)
        {
            builder.PushTransform(contentTransform);
        }

        _active.Add(content);
        try
        {
            host.RenderContent(builder, content, contentWidth, contentHeight);
        }
        finally
        {
            _active.RemoveAt(_active.Count - 1);
        }

        if (transformed)
        {
            builder.PopTransform();
        }

        if (clipsOpened > 0)
        {
            builder.PopClip();
        }

        if (layers > 0)
        {
            builder.PopLayer();
        }

        subList = builder.EndSubList();
        _tiles[key] = subList;
        return true;
    }

    private static Path CreateRectangle(RectangleF bounds)
    {
        float right = bounds.X + bounds.Width;
        float bottom = bounds.Y + bounds.Height;
        return new PathBuilder()
            .MoveTo(new Vector2(bounds.X, bounds.Y))
            .LineTo(new Vector2(right, bounds.Y))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(bounds.X, bottom))
            .Close()
            .ToPath();
    }

    private static bool IsFloat(double value)
    {
        return double.IsFinite(value) && float.IsFinite((float)value);
    }

    // What a rendered tile depends on: the builder that owns the sub-list, the element whose content it is, the tile and the transform
    // of the content, the opacity, the clip and the size that percentages refer to.
    private readonly record struct TileKey(
        DisplayListBuilder Builder,
        SvgElement Content,
        RectangleF Tile,
        Matrix3x2 ContentTransform,
        float Opacity,
        bool Clips,
        double ContentWidth,
        double ContentHeight);
}
