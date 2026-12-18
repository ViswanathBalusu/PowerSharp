// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Layers;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>The kind of a filter primitive that the graph evaluates.</summary>
internal enum FilterPrimitiveKind : byte
{
    /// <summary><c>feGaussianBlur</c>.</summary>
    GaussianBlur,

    /// <summary><c>feOffset</c>.</summary>
    Offset,

    /// <summary><c>feFlood</c>.</summary>
    Flood,

    /// <summary><c>feMerge</c>.</summary>
    Merge,

    /// <summary><c>feColorMatrix</c>.</summary>
    ColorMatrix,

    /// <summary><c>feComposite</c>.</summary>
    Composite,

    /// <summary><c>feBlend</c>.</summary>
    Blend,

    /// <summary><c>feDropShadow</c>.</summary>
    DropShadow,

    /// <summary><c>feComponentTransfer</c>.</summary>
    ComponentTransfer,

    /// <summary><c>feMorphology</c> (FR-IMG-521).</summary>
    Morphology,

    /// <summary><c>feImage</c> (FR-IMG-521).</summary>
    Image,

    /// <summary><c>feTile</c> (FR-IMG-521).</summary>
    Tile,
}

/// <summary>What an <c>in</c> or <c>in2</c> attribute names.</summary>
internal enum FilterInputKind : byte
{
    /// <summary><c>SourceGraphic</c>: the rendering of the element.</summary>
    SourceGraphic,

    /// <summary><c>SourceAlpha</c>: the alpha of the rendering with black colour.</summary>
    SourceAlpha,

    /// <summary>Transparent black: <c>BackgroundImage</c>, <c>BackgroundAlpha</c>, <c>FillPaint</c> and <c>StrokePaint</c>, which Filter Effects 1 does not define.</summary>
    Empty,

    /// <summary>The result of an earlier primitive.</summary>
    Result,
}

/// <summary>The input of a primitive.</summary>
/// <param name="Kind">What it names.</param>
/// <param name="Node">For <see cref="FilterInputKind.Result"/> the index of the earlier primitive; 0 otherwise.</param>
internal readonly record struct FilterInput(FilterInputKind Kind, int Node);

/// <summary>How the region of a <c>filter</c> element resolved (<see cref="SvgFilterGraph.TryResolveRegion"/>).</summary>
internal enum FilterRegionStatus : byte
{
    /// <summary>The region is usable.</summary>
    Ok,

    /// <summary>The filter covers nothing: the element is not rendered (an <c>objectBoundingBox</c> unit on an element without a box, a region without width or height).</summary>
    NotRendered,
}

/// <summary>
/// The geometry of one evaluation of a filter graph: the filter region in the user space of the filtered element and the pixel grid that
/// covers it exactly, the box that <c>objectBoundingBox</c> units of primitives refer to, and the viewport that percentages refer to.
/// </summary>
/// <param name="RegionX">The left of the filter region in user units.</param>
/// <param name="RegionY">The top of the filter region.</param>
/// <param name="RegionWidth">The width of the filter region, greater than 0.</param>
/// <param name="RegionHeight">The height of the filter region, greater than 0.</param>
/// <param name="PixelWidth">The width of the pixel grid; the grid maps the region exactly, so the scale is <c>PixelWidth / RegionWidth</c> pixels per user unit.</param>
/// <param name="PixelHeight">The height of the pixel grid.</param>
/// <param name="BoundingBox">The object bounding box of the filtered element, or <see langword="null"/> when it has none.</param>
/// <param name="PrimitiveUnitsBoundingBox">Whether <c>primitiveUnits</c> is <c>objectBoundingBox</c>.</param>
/// <param name="ViewportWidth">The width that percentages refer to.</param>
/// <param name="ViewportHeight">The height that percentages refer to.</param>
internal readonly record struct FilterFrame(
    double RegionX,
    double RegionY,
    double RegionWidth,
    double RegionHeight,
    int PixelWidth,
    int PixelHeight,
    RectangleF? BoundingBox,
    bool PrimitiveUnitsBoundingBox,
    double ViewportWidth,
    double ViewportHeight)
{
    /// <summary>Gets the pixels per user unit along x.</summary>
    internal double ScaleX => PixelWidth / RegionWidth;

    /// <summary>Gets the pixels per user unit along y.</summary>
    internal double ScaleY => PixelHeight / RegionHeight;
}

/// <summary>The filter region of a <c>filter</c> element in user space, with the units of its primitives.</summary>
/// <param name="X">The left.</param>
/// <param name="Y">The top.</param>
/// <param name="Width">The width, greater than 0.</param>
/// <param name="Height">The height, greater than 0.</param>
/// <param name="PrimitiveUnitsBoundingBox">Whether <c>primitiveUnits</c> is <c>objectBoundingBox</c>.</param>
/// <param name="BoundingBox">The bounding box that the units refer to, or <see langword="null"/> when no unit needs one.</param>
internal readonly record struct FilterRegion(double X, double Y, double Width, double Height, bool PrimitiveUnitsBoundingBox, RectangleF? BoundingBox);

/// <summary>
/// A filter primitive with its attributes read: the input references, the operating colour space and the parameters of its kind
/// (spec 14 section 6.9.10). Lengths are in the units of <c>primitiveUnits</c>, not yet in user units or pixels.
/// </summary>
internal sealed class FilterNode
{
    internal FilterNode(SvgElement element, SvgStyle style, FilterPrimitiveKind kind, FilterColorSpace space, FilterInput[] inputs)
    {
        Element = element;
        Style = style;
        Kind = kind;
        Space = space;
        Inputs = inputs;
    }

    /// <summary>Gets the primitive element.</summary>
    internal SvgElement Element { get; }

    /// <summary>Gets the style of the primitive element, which inherits from the <c>filter</c> element and its ancestors.</summary>
    internal SvgStyle Style { get; }

    /// <summary>Gets the kind of primitive.</summary>
    internal FilterPrimitiveKind Kind { get; }

    /// <summary>Gets the colour space the primitive works in.</summary>
    internal FilterColorSpace Space { get; }

    /// <summary>Gets the inputs: one (<c>in</c>), two for <c>feComposite</c> and <c>feBlend</c> (<c>in</c>, <c>in2</c>), any number for <c>feMerge</c>, none for <c>feFlood</c>.</summary>
    internal FilterInput[] Inputs { get; }

    /// <summary>Gets the <c>stdDeviation</c> along x.</summary>
    internal double StdDeviationX { get; init; }

    /// <summary>Gets the <c>stdDeviation</c> along y.</summary>
    internal double StdDeviationY { get; init; }

    /// <summary>Gets the <c>edgeMode</c> of a blur.</summary>
    internal FilterEdgeMode Edge { get; init; }

    /// <summary>Gets the <c>dx</c>.</summary>
    internal double Dx { get; init; }

    /// <summary>Gets the <c>dy</c>.</summary>
    internal double Dy { get; init; }

    /// <summary>Gets the colour of a flood or a drop shadow, not premultiplied, in sRGB.</summary>
    internal ColorF FloodColor { get; init; }

    /// <summary>Gets the 4 × 5 matrix of a colour matrix.</summary>
    internal double[] Matrix { get; init; } = [];

    /// <summary>Gets the operator of a composite.</summary>
    internal FilterCompositeOperator Operator { get; init; }

    /// <summary>Gets the coefficient <c>k1</c> of an arithmetic composite.</summary>
    internal double K1 { get; init; }

    /// <summary>Gets the coefficient <c>k2</c>.</summary>
    internal double K2 { get; init; }

    /// <summary>Gets the coefficient <c>k3</c>.</summary>
    internal double K3 { get; init; }

    /// <summary>Gets the coefficient <c>k4</c>.</summary>
    internal double K4 { get; init; }

    /// <summary>Gets the blend mode of a blend.</summary>
    internal BlendMode Mode { get; init; }

    /// <summary>Gets the transfer functions of red, green, blue and alpha of a component transfer.</summary>
    internal FilterTransfer[] Transfers { get; init; } = [];

    /// <summary>Gets the <c>radius</c> of a morphology along x.</summary>
    internal double RadiusX { get; init; }

    /// <summary>Gets the <c>radius</c> of a morphology along y.</summary>
    internal double RadiusY { get; init; }

    /// <summary>Gets a value that tells whether a morphology dilates (<c>operator="dilate"</c>) rather than erodes.</summary>
    internal bool Dilate { get; init; }
}

/// <summary>
/// The graph of the primitives of a <c>filter</c> element and its evaluation on pixels (spec 14 section 6.9.10, FR-IMG-520, after Filter
/// Effects Module Level 1): the filter region, the primitive subregions, the inputs and results, the colour space of each primitive and
/// the nine supported primitives.
/// </summary>
/// <remarks>
/// <para>
/// <b>Region.</b> <c>x</c>, <c>y</c>, <c>width</c> and <c>height</c> of the <c>filter</c> are by default −10%, −10%, 120% and 120%; with
/// <c>filterUnits</c> <c>objectBoundingBox</c> (the default) they are fractions of the bounding box of the element, with
/// <c>userSpaceOnUse</c> lengths in its user space. A region without width or height, or <c>objectBoundingBox</c> units on an element
/// without a box with a width and a height, hides the element. Primitive lengths (<c>x</c>, <c>y</c>, <c>width</c>, <c>height</c>,
/// <c>stdDeviation</c>, <c>dx</c>, <c>dy</c>) are in user units, or with <c>primitiveUnits</c> <c>objectBoundingBox</c> fractions of the box.
/// </para>
/// <para>
/// <b>Subregions.</b> A primitive's result is clipped to its subregion, a rectangle of whole pixels (the edges are rounded to the nearest
/// pixel). A coordinate that the primitive does not give defaults to that of the union of the subregions of the primitives it takes as
/// input; with no such input, or with one of the standard inputs among them, it defaults to the filter region. A subregion without
/// width or height makes the result transparent black.
/// </para>
/// <para>
/// <b>Inputs.</b> <c>in</c> is <c>SourceGraphic</c>, <c>SourceAlpha</c> or the <c>result</c> of an earlier primitive; without it (or with a
/// name that no earlier primitive gave) the input is the previous primitive, or <c>SourceGraphic</c> for the first. The inputs
/// <c>BackgroundImage</c>, <c>BackgroundAlpha</c>, <c>FillPaint</c> and <c>StrokePaint</c> are transparent black. The result of the last
/// primitive is the result of the filter.
/// </para>
/// <para>
/// <b>Colour space.</b> Each primitive works in the space that <c>color-interpolation-filters</c> names on it (<c>linearRGB</c> by default;
/// <c>sRGB</c> and <c>auto</c> are sRGB); its inputs are converted into that space and its result stays in it until a later primitive needs
/// another. <c>flood-color</c> is converted too. The result of the filter is converted to sRGB.
/// </para>
/// <para>
/// <b>Primitives.</b> <c>feGaussianBlur</c> (<c>stdDeviation</c> of one or two numbers, <c>edgeMode</c>; a zero or negative value passes the
/// input through; zero in one direction blurs only the other), <c>feOffset</c> (rounded to whole pixels), <c>feFlood</c>,
/// <c>feMerge</c>, <c>feColorMatrix</c> (<c>matrix</c>, <c>saturate</c>, <c>hueRotate</c>, <c>luminanceToAlpha</c>), <c>feComposite</c> (all
/// operators, <c>k1</c> to <c>k4</c>), <c>feBlend</c> (all blend modes of Compositing and Blending 1), <c>feDropShadow</c> and
/// <c>feComponentTransfer</c> (<c>identity</c>, <c>table</c>, <c>discrete</c>, <c>linear</c>, <c>gamma</c>); and, for FR-IMG-521,
/// <c>feMorphology</c> (<c>radius</c> of one or two numbers rounded to whole pixels, <c>erode</c> or <c>dilate</c>; a zero or negative radius
/// passes the input through), <c>feTile</c> (the subregion of its input repeated over its own) and <c>feImage</c> (an image that the caller
/// prepares, see <see cref="Evaluate(FilterImage, in FilterFrame, Func{FilterNode, FilterImage}, CancellationToken)"/>; it has no input, so its default subregion is the filter region). Any other primitive of the
/// filter module makes <see cref="UnsupportedPrimitive"/> name it, and the whole filter is then not evaluated.
/// </para>
/// <para>
/// <b>Safety.</b> The graph is built once per <c>filter</c> element and is immutable. The number of primitives is bounded by
/// <see cref="MaxPrimitives"/>, the images that a primitive no later primitive reads are released as soon as the last reader is done, and the
/// pixel grid is sized against <c>MaxPixels</c> by the caller before anything is allocated.
/// </para>
/// </remarks>
internal sealed class SvgFilterGraph
{
    /// <summary>The most primitives that one filter keeps; the rest is ignored. Each result is an image, so the count bounds the work of a filter.</summary>
    internal const int MaxPrimitives = 256;

    private static readonly SvgLength s_defaultOrigin = new(-10.0, SvgLengthUnit.Percent);

    private static readonly SvgLength s_defaultSize = new(120.0, SvgLengthUnit.Percent);

    private readonly FilterNode[] _nodes;
    private readonly int[] _lastUse;

    private SvgFilterGraph(SvgElement filter, FilterNode[] nodes, string? unsupported, bool truncated, bool emptyInput)
    {
        Filter = filter;
        _nodes = nodes;
        UnsupportedPrimitive = unsupported;
        IsTruncated = truncated;
        UsesEmptyInput = emptyInput;
        _lastUse = ComputeLastUse(nodes);
    }

    /// <summary>Gets the <c>filter</c> element.</summary>
    internal SvgElement Filter { get; }

    /// <summary>Gets the primitives in document order.</summary>
    internal IReadOnlyList<FilterNode> Nodes => _nodes;

    /// <summary>Gets the name of the first primitive element of the filter module that is not supported, or <see langword="null"/> when the filter can be evaluated.</summary>
    internal string? UnsupportedPrimitive { get; }

    /// <summary>Gets a value that tells whether primitives beyond <see cref="MaxPrimitives"/> were dropped.</summary>
    internal bool IsTruncated { get; }

    /// <summary>Gets a value that tells whether a primitive names an input that Filter Effects 1 does not define (<c>BackgroundImage</c> and the like), which is transparent black.</summary>
    internal bool UsesEmptyInput { get; }

    /// <summary>Reads the primitives of a <c>filter</c> element.</summary>
    /// <param name="filter">The <c>filter</c> element.</param>
    /// <param name="cascade">The cascade, for the styles of the primitives.</param>
    /// <returns>The graph; check <see cref="UnsupportedPrimitive"/> before evaluating it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static SvgFilterGraph Create(SvgElement filter, Cascade cascade)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(cascade);
        var nodes = new List<FilterNode>();
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        string? unsupported = null;
        bool truncated = false;
        bool emptyInput = false;
        foreach (SvgElement child in filter.ChildElements)
        {
            if (IsUnsupportedPrimitive(child.Name))
            {
                unsupported ??= child.Name;
                continue;
            }

            if (!TryGetKind(child.Name, out FilterPrimitiveKind kind))
            {
                continue;
            }

            if (nodes.Count >= MaxPrimitives)
            {
                truncated = true;
                break;
            }

            SvgStyle style = cascade.GetStyle(child);
            FilterColorSpace space = style.GetValue(CssProperty.ColorInterpolationFilters) == "linearrgb" ? FilterColorSpace.LinearRgb : FilterColorSpace.Srgb;
            FilterInput[] inputs = ReadInputs(child, kind, nodes.Count, names, ref emptyInput);
            FilterNode node = ReadParameters(child, style, kind, space, inputs, cascade);
            string? result = child.GetAttribute("result")?.Trim();
            if (!string.IsNullOrEmpty(result))
            {
                names[result] = nodes.Count;
            }

            nodes.Add(node);
        }

        return new SvgFilterGraph(filter, [.. nodes], unsupported, truncated, emptyInput);
    }

    /// <summary>Resolves the filter region and the units of the primitives of a <c>filter</c> element.</summary>
    /// <param name="filter">The <c>filter</c> element.</param>
    /// <param name="style">The style of the <c>filter</c> element, for its font size.</param>
    /// <param name="bounds">Gets the object bounding box of the filtered element in its user space; computed only when a unit needs it. <see langword="null"/> result: the element has no box.</param>
    /// <param name="viewportWidth">The width that percentages refer to.</param>
    /// <param name="viewportHeight">The height that percentages refer to.</param>
    /// <param name="region">The region when the result is <see cref="FilterRegionStatus.Ok"/>.</param>
    /// <returns>How it ended.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static FilterRegionStatus TryResolveRegion(
        SvgElement filter,
        SvgStyle style,
        Func<RectangleF?> bounds,
        double viewportWidth,
        double viewportHeight,
        out FilterRegion region)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(bounds);
        region = default;
        bool regionInBox = !string.Equals(filter.GetAttribute("filterUnits")?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        bool primitivesInBox = string.Equals(filter.GetAttribute("primitiveUnits")?.Trim(), "objectBoundingBox", StringComparison.Ordinal);
        RectangleF? box = null;
        if (regionInBox || primitivesInBox)
        {
            if (bounds() is not { Width: > 0f, Height: > 0f } found)
            {
                return FilterRegionStatus.NotRendered;
            }

            box = found;
        }

        var context = SvgLengthContext.ForElement(style, viewportWidth, viewportHeight);
        double x = ReadLength(filter.GetAttribute("x"), s_defaultOrigin, SvgLengthAxis.X, regionInBox, context);
        double y = ReadLength(filter.GetAttribute("y"), s_defaultOrigin, SvgLengthAxis.Y, regionInBox, context);
        double width = ReadLength(filter.GetAttribute("width"), s_defaultSize, SvgLengthAxis.X, regionInBox, context);
        double height = ReadLength(filter.GetAttribute("height"), s_defaultSize, SvgLengthAxis.Y, regionInBox, context);
        if (regionInBox && box is { } b)
        {
            x = b.X + (x * b.Width);
            y = b.Y + (y * b.Height);
            width *= b.Width;
            height *= b.Height;
        }

        if (!double.IsFinite(x) || !double.IsFinite(y) || !(width > 0.0) || !(height > 0.0) || !double.IsFinite(width) || !double.IsFinite(height))
        {
            return FilterRegionStatus.NotRendered;
        }

        region = new FilterRegion(x, y, width, height, primitivesInBox, primitivesInBox ? box : null);
        return FilterRegionStatus.Ok;
    }

    /// <summary>
    /// Evaluates the filter on the rendering of the element.
    /// </summary>
    /// <param name="source">The rendering of the element (<c>SourceGraphic</c>) in sRGB, <c>PixelWidth × PixelHeight</c> pixels, covering the filter region.</param>
    /// <param name="frame">The geometry of the evaluation.</param>
    /// <param name="ct">The token that cancels the evaluation.</param>
    /// <returns>The result of the last primitive in sRGB, or a transparent image when the filter has no primitive.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> does not have the size of the frame.</exception>
    /// <exception cref="InvalidOperationException"><see cref="UnsupportedPrimitive"/> is not <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal FilterImage Evaluate(FilterImage source, in FilterFrame frame, CancellationToken ct)
    {
        return Evaluate(source, frame, null, ct);
    }

    /// <summary>
    /// Evaluates the filter on the rendering of the element, with the images of its <c>feImage</c> primitives.
    /// </summary>
    /// <param name="source">The rendering of the element (<c>SourceGraphic</c>) in sRGB, <c>PixelWidth × PixelHeight</c> pixels, covering the filter region.</param>
    /// <param name="frame">The geometry of the evaluation.</param>
    /// <param name="images">Gives the image of an <c>feImage</c> primitive in sRGB, premultiplied, of the size of the grid and placed on it, or <see langword="null"/> (also when there is no provider) for transparent black.</param>
    /// <param name="ct">The token that cancels the evaluation.</param>
    /// <returns>The result of the last primitive in sRGB, or a transparent image when the filter has no primitive.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> does not have the size of the frame.</exception>
    /// <exception cref="InvalidOperationException"><see cref="UnsupportedPrimitive"/> is not <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal FilterImage Evaluate(FilterImage source, in FilterFrame frame, Func<FilterNode, FilterImage?>? images, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (UnsupportedPrimitive is not null)
        {
            throw new InvalidOperationException("A filter with an unsupported primitive cannot be evaluated.");
        }

        if (source.Width != frame.PixelWidth || source.Height != frame.PixelHeight)
        {
            throw new ArgumentException("The source image must have the size of the frame.", nameof(source));
        }

        var run = new Evaluation(this, source, frame, images, ct);
        return run.Run();
    }

    /// <summary>Resolves the subregion of a primitive without inputs (<c>feImage</c>, <c>feFlood</c>), whose missing coordinates are those of the filter region.</summary>
    /// <param name="node">The primitive.</param>
    /// <param name="frame">The geometry of the evaluation.</param>
    /// <returns>The subregion in the user space of the filtered element: x, y, width and height.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    internal static (double X, double Y, double Width, double Height) ResolveOwnSubregion(FilterNode node, in FilterFrame frame)
    {
        ArgumentNullException.ThrowIfNull(node);
        UserRect rect = ApplySubregionAttributes(node, frame, new UserRect(frame.RegionX, frame.RegionY, frame.RegionWidth, frame.RegionHeight));
        return (rect.X, rect.Y, rect.Width, rect.Height);
    }

    // x, y, width and height of the primitive; a missing one is that of the fallback.
    private static UserRect ApplySubregionAttributes(FilterNode node, in FilterFrame frame, UserRect fallback)
    {
        SvgElement element = node.Element;
        var context = SvgLengthContext.ForElement(node.Style, frame.ViewportWidth, frame.ViewportHeight);
        RectangleF? box = frame.PrimitiveUnitsBoundingBox ? frame.BoundingBox : null;
        double x = fallback.X;
        double y = fallback.Y;
        double width = fallback.Width;
        double height = fallback.Height;
        if (TryReadSubregionLength(element.GetAttribute("x"), SvgLengthAxis.X, box, context, out double value, isOrigin: true))
        {
            x = value;
        }

        if (TryReadSubregionLength(element.GetAttribute("y"), SvgLengthAxis.Y, box, context, out value, isOrigin: true))
        {
            y = value;
        }

        if (TryReadSubregionLength(element.GetAttribute("width"), SvgLengthAxis.X, box, context, out value, isOrigin: false))
        {
            width = value;
        }

        if (TryReadSubregionLength(element.GetAttribute("height"), SvgLengthAxis.Y, box, context, out value, isOrigin: false))
        {
            height = value;
        }

        return new UserRect(x, y, width, height);
    }

    private static bool TryReadSubregionLength(string? text, SvgLengthAxis axis, RectangleF? box, in SvgLengthContext context, out double value, bool isOrigin)
    {
        value = 0.0;
        if (text is null || !SvgLength.TryParse(text, out SvgLength length))
        {
            return false;
        }

        if (box is { } b)
        {
            double fraction = length.Unit == SvgLengthUnit.Percent ? length.Value / 100.0 : length.Value;
            double extent = axis == SvgLengthAxis.X ? b.Width : b.Height;
            double origin = axis == SvgLengthAxis.X ? b.X : b.Y;
            value = isOrigin ? origin + (fraction * extent) : fraction * extent;
            return true;
        }

        value = context.Resolve(length, axis);
        return true;
    }

    private static int[] ComputeLastUse(FilterNode[] nodes)
    {
        int[] last = new int[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            last[i] = Math.Max(last[i], i);
            foreach (FilterInput input in nodes[i].Inputs)
            {
                if (input.Kind == FilterInputKind.Result)
                {
                    last[input.Node] = Math.Max(last[input.Node], i);
                }
            }
        }

        return last;
    }

    private static bool TryGetKind(string name, out FilterPrimitiveKind kind)
    {
        switch (name)
        {
            case "feGaussianBlur":
                kind = FilterPrimitiveKind.GaussianBlur;
                return true;
            case "feOffset":
                kind = FilterPrimitiveKind.Offset;
                return true;
            case "feFlood":
                kind = FilterPrimitiveKind.Flood;
                return true;
            case "feMerge":
                kind = FilterPrimitiveKind.Merge;
                return true;
            case "feColorMatrix":
                kind = FilterPrimitiveKind.ColorMatrix;
                return true;
            case "feComposite":
                kind = FilterPrimitiveKind.Composite;
                return true;
            case "feBlend":
                kind = FilterPrimitiveKind.Blend;
                return true;
            case "feDropShadow":
                kind = FilterPrimitiveKind.DropShadow;
                return true;
            case "feComponentTransfer":
                kind = FilterPrimitiveKind.ComponentTransfer;
                return true;
            case "feMorphology":
                kind = FilterPrimitiveKind.Morphology;
                return true;
            case "feImage":
                kind = FilterPrimitiveKind.Image;
                return true;
            case "feTile":
                kind = FilterPrimitiveKind.Tile;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    // The primitives of the filter module that are not evaluated; they disable the whole filter.
    private static bool IsUnsupportedPrimitive(string name)
    {
        return name is "feConvolveMatrix" or "feDiffuseLighting" or "feDisplacementMap" or "feSpecularLighting" or "feTurbulence";
    }

    private static FilterInput[] ReadInputs(SvgElement element, FilterPrimitiveKind kind, int index, Dictionary<string, int> names, ref bool emptyInput)
    {
        switch (kind)
        {
            case FilterPrimitiveKind.Flood or FilterPrimitiveKind.Image:
                return [];
            case FilterPrimitiveKind.Composite or FilterPrimitiveKind.Blend:
                return [ReadInput(element.GetAttribute("in"), index, names, ref emptyInput), ReadInput(element.GetAttribute("in2"), index, names, ref emptyInput)];
            case FilterPrimitiveKind.Merge:
                var merge = new List<FilterInput>();
                foreach (SvgElement child in element.ChildElements)
                {
                    if (child.Name == "feMergeNode" && merge.Count < MaxPrimitives)
                    {
                        merge.Add(ReadInput(child.GetAttribute("in"), index, names, ref emptyInput));
                    }
                }

                return [.. merge];
            default:
                return [ReadInput(element.GetAttribute("in"), index, names, ref emptyInput)];
        }
    }

    private static FilterInput ReadInput(string? value, int index, Dictionary<string, int> names, ref bool emptyInput)
    {
        switch (value?.Trim())
        {
            case "SourceGraphic":
                return new FilterInput(FilterInputKind.SourceGraphic, 0);
            case "SourceAlpha":
                return new FilterInput(FilterInputKind.SourceAlpha, 0);
            case "BackgroundImage" or "BackgroundAlpha" or "FillPaint" or "StrokePaint":
                emptyInput = true;
                return new FilterInput(FilterInputKind.Empty, 0);
            case { Length: > 0 } name when names.TryGetValue(name, out int node):
                return new FilterInput(FilterInputKind.Result, node);
            default:
                // No input, or a name that no earlier primitive gave: the previous result, or the source for the first primitive.
                return index == 0 ? new FilterInput(FilterInputKind.SourceGraphic, 0) : new FilterInput(FilterInputKind.Result, index - 1);
        }
    }

    private static FilterNode ReadParameters(SvgElement element, SvgStyle style, FilterPrimitiveKind kind, FilterColorSpace space, FilterInput[] inputs, Cascade cascade)
    {
        switch (kind)
        {
            case FilterPrimitiveKind.GaussianBlur:
                (double sx, double sy) = ReadNumberPair(element.GetAttribute("stdDeviation"), 0.0, 0.0);
                return new FilterNode(element, style, kind, space, inputs)
                {
                    StdDeviationX = sx,
                    StdDeviationY = sy,
                    Edge = element.GetAttribute("edgeMode")?.Trim() switch
                    {
                        "duplicate" => FilterEdgeMode.Duplicate,
                        "wrap" => FilterEdgeMode.Wrap,
                        _ => FilterEdgeMode.None,
                    },
                };
            case FilterPrimitiveKind.Offset:
                return new FilterNode(element, style, kind, space, inputs)
                {
                    Dx = ReadNumber(element.GetAttribute("dx"), 0.0),
                    Dy = ReadNumber(element.GetAttribute("dy"), 0.0),
                };
            case FilterPrimitiveKind.Flood:
                return new FilterNode(element, style, kind, space, inputs) { FloodColor = ReadFloodColor(style) };
            case FilterPrimitiveKind.DropShadow:
                (double dsx, double dsy) = ReadNumberPair(element.GetAttribute("stdDeviation"), 2.0, 2.0);
                return new FilterNode(element, style, kind, space, inputs)
                {
                    StdDeviationX = dsx,
                    StdDeviationY = dsy,
                    Dx = ReadNumber(element.GetAttribute("dx"), 2.0),
                    Dy = ReadNumber(element.GetAttribute("dy"), 2.0),
                    FloodColor = ReadFloodColor(style),
                };
            case FilterPrimitiveKind.ColorMatrix:
                return new FilterNode(element, style, kind, space, inputs) { Matrix = ReadColorMatrix(element) };
            case FilterPrimitiveKind.Composite:
                return new FilterNode(element, style, kind, space, inputs)
                {
                    Operator = element.GetAttribute("operator")?.Trim() switch
                    {
                        "in" => FilterCompositeOperator.In,
                        "out" => FilterCompositeOperator.Out,
                        "atop" => FilterCompositeOperator.Atop,
                        "xor" => FilterCompositeOperator.Xor,
                        "arithmetic" => FilterCompositeOperator.Arithmetic,
                        _ => FilterCompositeOperator.Over,
                    },
                    K1 = ReadNumber(element.GetAttribute("k1"), 0.0),
                    K2 = ReadNumber(element.GetAttribute("k2"), 0.0),
                    K3 = ReadNumber(element.GetAttribute("k3"), 0.0),
                    K4 = ReadNumber(element.GetAttribute("k4"), 0.0),
                };
            case FilterPrimitiveKind.Blend:
                return new FilterNode(element, style, kind, space, inputs) { Mode = ReadBlendMode(element.GetAttribute("mode")) };
            case FilterPrimitiveKind.ComponentTransfer:
                return new FilterNode(element, style, kind, space, inputs) { Transfers = ReadTransfers(element) };
            case FilterPrimitiveKind.Morphology:
                (double rx, double ry) = ReadNumberPair(element.GetAttribute("radius"), 0.0, 0.0);
                return new FilterNode(element, style, kind, space, inputs)
                {
                    RadiusX = rx,
                    RadiusY = ry,
                    Dilate = string.Equals(element.GetAttribute("operator")?.Trim(), "dilate", StringComparison.Ordinal),
                };
            default:
                return new FilterNode(element, style, kind, space, inputs);
        }
    }

    private static ColorF ReadFloodColor(SvgStyle style)
    {
        ColorF color = style.GetColor(CssProperty.FloodColor);
        float opacity = SvgPainter.GetOpacity(style, CssProperty.FloodOpacity);
        return new ColorF(color.R, color.G, color.B, color.A * opacity);
    }

    private static BlendMode ReadBlendMode(string? value)
    {
        return value?.Trim() switch
        {
            "multiply" => BlendMode.Multiply,
            "screen" => BlendMode.Screen,
            "overlay" => BlendMode.Overlay,
            "darken" => BlendMode.Darken,
            "lighten" => BlendMode.Lighten,
            "color-dodge" => BlendMode.ColorDodge,
            "color-burn" => BlendMode.ColorBurn,
            "hard-light" => BlendMode.HardLight,
            "soft-light" => BlendMode.SoftLight,
            "difference" => BlendMode.Difference,
            "exclusion" => BlendMode.Exclusion,
            "hue" => BlendMode.Hue,
            "saturation" => BlendMode.Saturation,
            "color" => BlendMode.Color,
            "luminosity" => BlendMode.Luminosity,
            _ => BlendMode.Normal,
        };
    }

    private static double[] ReadColorMatrix(SvgElement element)
    {
        string? values = element.GetAttribute("values");
        switch (element.GetAttribute("type")?.Trim())
        {
            case "saturate":
                {
                    double s = ReadNumberList(values) is { Count: 1 } one ? Math.Max(0.0, one[0]) : 1.0;
                    return
                    [
                        0.213 + (0.787 * s), 0.715 - (0.715 * s), 0.072 - (0.072 * s), 0, 0,
                        0.213 - (0.213 * s), 0.715 + (0.285 * s), 0.072 - (0.072 * s), 0, 0,
                        0.213 - (0.213 * s), 0.715 - (0.715 * s), 0.072 + (0.928 * s), 0, 0,
                        0, 0, 0, 1, 0,
                    ];
                }

            case "hueRotate":
                {
                    double degrees = ReadNumberList(values) is { Count: 1 } one ? one[0] : 0.0;
                    (double sin, double cos) = DeterministicMath.SinCos(degrees * Math.PI / 180.0);
                    return
                    [
                        0.213 + (cos * 0.787) - (sin * 0.213), 0.715 - (cos * 0.715) - (sin * 0.715), 0.072 - (cos * 0.072) + (sin * 0.928), 0, 0,
                        0.213 - (cos * 0.213) + (sin * 0.143), 0.715 + (cos * 0.285) + (sin * 0.140), 0.072 - (cos * 0.072) - (sin * 0.283), 0, 0,
                        0.213 - (cos * 0.213) - (sin * 0.787), 0.715 - (cos * 0.715) + (sin * 0.715), 0.072 + (cos * 0.928) + (sin * 0.072), 0, 0,
                        0, 0, 0, 1, 0,
                    ];
                }

            case "luminanceToAlpha":
                return
                [
                    0, 0, 0, 0, 0,
                    0, 0, 0, 0, 0,
                    0, 0, 0, 0, 0,
                    0.2125, 0.7154, 0.0721, 0, 0,
                ];
            default:
                return ReadNumberList(values) is { Count: 20 } list
                    ? [.. list]
                    : [1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0];
        }
    }

    private static FilterTransfer[] ReadTransfers(SvgElement element)
    {
        FilterTransfer[] transfers = [FilterTransfer.Identity, FilterTransfer.Identity, FilterTransfer.Identity, FilterTransfer.Identity];
        foreach (SvgElement child in element.ChildElements)
        {
            int channel = child.Name switch
            {
                "feFuncR" => 0,
                "feFuncG" => 1,
                "feFuncB" => 2,
                "feFuncA" => 3,
                _ => -1,
            };
            if (channel >= 0)
            {
                // The last function of a component wins.
                transfers[channel] = ReadTransfer(child);
            }
        }

        return transfers;
    }

    private static FilterTransfer ReadTransfer(SvgElement element)
    {
        FilterTransferKind kind = element.GetAttribute("type")?.Trim() switch
        {
            "table" => FilterTransferKind.Table,
            "discrete" => FilterTransferKind.Discrete,
            "linear" => FilterTransferKind.Linear,
            "gamma" => FilterTransferKind.Gamma,
            _ => FilterTransferKind.Identity,
        };
        List<double>? table = ReadNumberList(element.GetAttribute("tableValues"));
        return new FilterTransfer(
            kind,
            table is null ? [] : [.. table],
            ReadNumber(element.GetAttribute("slope"), 1.0),
            ReadNumber(element.GetAttribute("intercept"), 0.0),
            ReadNumber(element.GetAttribute("amplitude"), 1.0),
            ReadNumber(element.GetAttribute("exponent"), 1.0),
            ReadNumber(element.GetAttribute("offset"), 0.0));
    }

    private static double ReadNumber(string? text, double fallback)
    {
        return ReadNumberList(text) is { Count: 1 } list ? list[0] : fallback;
    }

    // <number-optional-number>: one number for both directions, or two.
    private static (double X, double Y) ReadNumberPair(string? text, double fallbackX, double fallbackY)
    {
        List<double>? list = ReadNumberList(text);
        if (list is { Count: 1 })
        {
            return (list[0], list[0]);
        }

        return list is { Count: 2 } ? (list[0], list[1]) : (fallbackX, fallbackY);
    }

    // A list of numbers separated by whitespace and commas; null when the text is missing or holds anything else.
    private static List<double>? ReadNumberList(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var list = new List<double>();
        ReadOnlySpan<char> span = text;
        int position = 0;
        SvgNumber.SkipWhitespace(span, ref position);
        while (position < span.Length)
        {
            if (!SvgNumber.TryRead(span, ref position, out double value))
            {
                return null;
            }

            list.Add(value);
            SvgNumber.SkipSeparator(span, ref position);
        }

        return list;
    }

    private static double ReadLength(string? text, SvgLength fallback, SvgLengthAxis axis, bool boundingBoxUnits, in SvgLengthContext context)
    {
        SvgLength length = text is not null && SvgLength.TryParse(text, out SvgLength parsed) ? parsed : fallback;
        if (boundingBoxUnits)
        {
            return length.Unit == SvgLengthUnit.Percent ? length.Value / 100.0 : length.Value;
        }

        return context.Resolve(length, axis);
    }

    /// <summary>A rectangle in user space, in double precision.</summary>
    private readonly record struct UserRect(double X, double Y, double Width, double Height)
    {
        internal double Right => X + Width;

        internal double Bottom => Y + Height;

        internal static UserRect Union(UserRect a, UserRect b)
        {
            double x = Math.Min(a.X, b.X);
            double y = Math.Min(a.Y, b.Y);
            return new UserRect(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
        }
    }

    private sealed record NodeResult(FilterImage Image, FilterColorSpace Space, UserRect Subregion);

    /// <summary>One run of the graph: the results so far and the caches of converted sources.</summary>
    private sealed class Evaluation
    {
        private readonly SvgFilterGraph _graph;
        private readonly FilterImage _source;
        private readonly FilterFrame _frame;
        private readonly Func<FilterNode, FilterImage?>? _images;
        private readonly CancellationToken _ct;
        private readonly NodeResult?[] _results;
        private readonly UserRect _region;
        private FilterImage? _sourceLinear;
        private FilterImage? _sourceAlpha;
        private FilterImage? _empty;

        internal Evaluation(SvgFilterGraph graph, FilterImage source, in FilterFrame frame, Func<FilterNode, FilterImage?>? images, CancellationToken ct)
        {
            _graph = graph;
            _source = source;
            _frame = frame;
            _images = images;
            _ct = ct;
            _results = new NodeResult?[graph._nodes.Length];
            _region = new UserRect(frame.RegionX, frame.RegionY, frame.RegionWidth, frame.RegionHeight);
        }

        internal FilterImage Run()
        {
            FilterNode[] nodes = _graph._nodes;
            if (nodes.Length == 0)
            {
                return new FilterImage(_frame.PixelWidth, _frame.PixelHeight);
            }

            for (int n = 0; n < nodes.Length; n++)
            {
                _ct.ThrowIfCancellationRequested();
                FilterNode node = nodes[n];
                UserRect subregion = ResolveSubregion(node);
                PixelRect pixels = ToPixels(subregion);
                FilterImage image = FilterPrimitives.ClipTo(Evaluate(node, pixels), pixels);
                _results[n] = new NodeResult(image, node.Space, subregion);
                for (int j = 0; j < n; j++)
                {
                    if (_graph._lastUse[j] <= n)
                    {
                        _results[j] = null;
                    }
                }
            }

            NodeResult last = _results[^1]!;
            return FilterPrimitives.ConvertSpace(last.Image, last.Space, FilterColorSpace.Srgb, _ct);
        }

        private FilterImage Evaluate(FilterNode node, PixelRect pixels)
        {
            int width = _frame.PixelWidth;
            int height = _frame.PixelHeight;
            switch (node.Kind)
            {
                case FilterPrimitiveKind.GaussianBlur:
                    {
                        FilterImage input = GetInput(node.Inputs[0], node.Space);
                        (double sx, double sy) = ScaleDeviation(node);
                        if (sx < 0.0 || sy < 0.0 || (sx == 0.0 && sy == 0.0))
                        {
                            return input;
                        }

                        return FilterPrimitives.GaussianBlur(input, pixels, sx, sy, node.Edge, _ct);
                    }

                case FilterPrimitiveKind.Offset:
                    {
                        FilterImage input = GetInput(node.Inputs[0], node.Space);
                        (int dx, int dy) = ScaleOffset(node);
                        return FilterPrimitives.Offset(input, dx, dy);
                    }

                case FilterPrimitiveKind.Flood:
                    {
                        (float r, float g, float b, float a) = FloodComponents(node);
                        return FilterPrimitives.Flood(width, height, r, g, b, a);
                    }

                case FilterPrimitiveKind.Merge:
                    {
                        var layers = new List<FilterImage>(node.Inputs.Length);
                        foreach (FilterInput input in node.Inputs)
                        {
                            layers.Add(GetInput(input, node.Space));
                        }

                        return FilterPrimitives.Merge(layers, width, height, _ct);
                    }

                case FilterPrimitiveKind.ColorMatrix:
                    return FilterPrimitives.ColorMatrix(GetInput(node.Inputs[0], node.Space), node.Matrix, _ct);
                case FilterPrimitiveKind.Composite:
                    return FilterPrimitives.Composite(
                        GetInput(node.Inputs[0], node.Space),
                        GetInput(node.Inputs[1], node.Space),
                        node.Operator,
                        node.K1,
                        node.K2,
                        node.K3,
                        node.K4,
                        _ct);
                case FilterPrimitiveKind.Blend:
                    return FilterPrimitives.Blend(GetInput(node.Inputs[0], node.Space), GetInput(node.Inputs[1], node.Space), node.Mode, _ct);
                case FilterPrimitiveKind.DropShadow:
                    return DropShadow(node, pixels);
                case FilterPrimitiveKind.Morphology:
                    {
                        FilterImage input = GetInput(node.Inputs[0], node.Space);
                        (double rx, double ry) = ScaleRadius(node);
                        if (!(rx > 0.0) || !(ry > 0.0))
                        {
                            // Filter Effects 1: a zero or negative radius disables the primitive; its result is the input.
                            return input;
                        }

                        return MorphologyImageTile.Morphology(input, pixels, RoundRadius(rx, width), RoundRadius(ry, height), node.Dilate, _ct);
                    }

                case FilterPrimitiveKind.Image:
                    {
                        FilterImage? image = _images?.Invoke(node);
                        if (image is null || image.Width != width || image.Height != height)
                        {
                            return _empty ??= new FilterImage(width, height);
                        }

                        return FilterPrimitives.ConvertSpace(image, FilterColorSpace.Srgb, node.Space, _ct);
                    }

                case FilterPrimitiveKind.Tile:
                    {
                        FilterImage input = GetInput(node.Inputs[0], node.Space);
                        return MorphologyImageTile.Tile(input, ToPixels(InputRegion(node.Inputs[0])), pixels, _ct);
                    }

                default:
                    return FilterPrimitives.ComponentTransfer(
                        GetInput(node.Inputs[0], node.Space),
                        node.Transfers[0],
                        node.Transfers[1],
                        node.Transfers[2],
                        node.Transfers[3],
                        _ct);
            }
        }

        // feDropShadow: the alpha of the input, blurred, offset, filled with the flood colour, with the input on top.
        private FilterImage DropShadow(FilterNode node, PixelRect pixels)
        {
            FilterImage input = GetInput(node.Inputs[0], node.Space);
            FilterImage shadow = FilterPrimitives.AlphaOnly(input);
            (double sx, double sy) = ScaleDeviation(node);
            if (sx > 0.0 || sy > 0.0)
            {
                shadow = FilterPrimitives.GaussianBlur(shadow, pixels, Math.Max(sx, 0.0), Math.Max(sy, 0.0), FilterEdgeMode.None, _ct);
            }

            (int dx, int dy) = ScaleOffset(node);
            shadow = FilterPrimitives.Offset(shadow, dx, dy);
            (float r, float g, float b, float a) = FloodComponents(node);
            shadow = FilterPrimitives.Colorize(shadow, r, g, b, a);
            return FilterPrimitives.Merge([shadow, input], _frame.PixelWidth, _frame.PixelHeight, _ct);
        }

        // The colour of a flood in the colour space of the primitive, not premultiplied.
        private static (float R, float G, float B, float A) FloodComponents(FilterNode node)
        {
            // The colour is sRGB: linear light needs it decoded, sRGB takes it as it is.
            ColorF color = node.FloodColor;
            bool linear = node.Space == FilterColorSpace.LinearRgb;
            return (
                linear ? FilterPrimitives.ConvertComponent(color.R, FilterColorSpace.LinearRgb) : color.R,
                linear ? FilterPrimitives.ConvertComponent(color.G, FilterColorSpace.LinearRgb) : color.G,
                linear ? FilterPrimitives.ConvertComponent(color.B, FilterColorSpace.LinearRgb) : color.B,
                Math.Clamp(color.A, 0f, 1f));
        }

        private FilterImage GetInput(FilterInput input, FilterColorSpace space)
        {
            switch (input.Kind)
            {
                case FilterInputKind.SourceGraphic:
                    return space == FilterColorSpace.Srgb ? _source : (_sourceLinear ??= FilterPrimitives.ConvertSpace(_source, FilterColorSpace.Srgb, space, _ct));
                case FilterInputKind.SourceAlpha:
                    return _sourceAlpha ??= FilterPrimitives.AlphaOnly(_source);
                case FilterInputKind.Empty:
                    return _empty ??= new FilterImage(_frame.PixelWidth, _frame.PixelHeight);
                default:
                    NodeResult result = _results[input.Node]!;
                    return FilterPrimitives.ConvertSpace(result.Image, result.Space, space, _ct);
            }
        }

        private UserRect InputRegion(FilterInput input)
        {
            return input.Kind == FilterInputKind.Result ? _results[input.Node]!.Subregion : _region;
        }

        // x, y, width and height of the primitive; a missing one is that of the union of the subregions of the inputs. feTile, whose
        // purpose is to repeat its input beyond it, defaults to the filter region (Filter Effects 1, filter primitive subregion).
        private UserRect ResolveSubregion(FilterNode node)
        {
            UserRect fallback = _region;
            bool allResults = node.Inputs.Length > 0 && node.Kind != FilterPrimitiveKind.Tile;
            foreach (FilterInput input in node.Inputs)
            {
                allResults &= input.Kind == FilterInputKind.Result;
            }

            if (allResults)
            {
                fallback = InputRegion(node.Inputs[0]);
                for (int i = 1; i < node.Inputs.Length; i++)
                {
                    fallback = UserRect.Union(fallback, InputRegion(node.Inputs[i]));
                }
            }

            return ApplySubregionAttributes(node, _frame, fallback);
        }

        // The subregion in whole pixels of the grid; empty when it has no width or height or is not finite.
        private PixelRect ToPixels(UserRect user)
        {
            if (!(user.Width > 0.0) || !(user.Height > 0.0) || !double.IsFinite(user.X) || !double.IsFinite(user.Y)
                || !double.IsFinite(user.Width) || !double.IsFinite(user.Height))
            {
                return new PixelRect(0, 0, 0, 0);
            }

            int x0 = RoundToGrid((user.X - _frame.RegionX) * _frame.ScaleX, _frame.PixelWidth);
            int x1 = RoundToGrid((user.Right - _frame.RegionX) * _frame.ScaleX, _frame.PixelWidth);
            int y0 = RoundToGrid((user.Y - _frame.RegionY) * _frame.ScaleY, _frame.PixelHeight);
            int y1 = RoundToGrid((user.Bottom - _frame.RegionY) * _frame.ScaleY, _frame.PixelHeight);
            return x1 <= x0 || y1 <= y0 ? new PixelRect(0, 0, 0, 0) : new PixelRect(x0, y0, x1 - x0, y1 - y0);
        }

        private static int RoundToGrid(double value, int max)
        {
            if (!(value > 0.0))
            {
                return 0;
            }

            return value >= max ? max : Math.Min(max, (int)Math.Floor(value + 0.5));
        }

        // stdDeviation in pixels; the sign is kept, so that a negative value can disable the blur.
        private (double X, double Y) ScaleDeviation(FilterNode node)
        {
            double x = node.StdDeviationX;
            double y = node.StdDeviationY;
            if (_frame.PrimitiveUnitsBoundingBox && _frame.BoundingBox is { } box)
            {
                x *= box.Width;
                y *= box.Height;
            }

            return (x * _frame.ScaleX, y * _frame.ScaleY);
        }

        // radius of a morphology in pixels; the sign is kept, so that a zero or negative value can disable it.
        private (double X, double Y) ScaleRadius(FilterNode node)
        {
            double x = node.RadiusX;
            double y = node.RadiusY;
            if (_frame.PrimitiveUnitsBoundingBox && _frame.BoundingBox is { } box)
            {
                x *= box.Width;
                y *= box.Height;
            }

            return (x * _frame.ScaleX, y * _frame.ScaleY);
        }

        // A radius in whole pixels, rounded to the nearest and bounded by the side of the grid (a wider window changes nothing).
        private static int RoundRadius(double value, int limit)
        {
            return value >= limit ? limit : (int)Math.Floor(value + 0.5);
        }

        // dx and dy in whole pixels, rounded to the nearest, within the grid.
        private (int X, int Y) ScaleOffset(FilterNode node)
        {
            double x = node.Dx;
            double y = node.Dy;
            if (_frame.PrimitiveUnitsBoundingBox && _frame.BoundingBox is { } box)
            {
                x *= box.Width;
                y *= box.Height;
            }

            return (RoundOffset(x * _frame.ScaleX, _frame.PixelWidth), RoundOffset(y * _frame.ScaleY, _frame.PixelHeight));
        }

        private static int RoundOffset(double value, int limit)
        {
            if (double.IsNaN(value))
            {
                return 0;
            }

            return (int)Math.Clamp(Math.Floor(value + 0.5), -limit, limit);
        }
    }
}
