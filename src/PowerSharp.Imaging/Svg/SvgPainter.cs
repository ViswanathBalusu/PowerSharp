// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Svg;

/// <summary>A part of the painting of a shape (the <c>paint-order</c> property of SVG 2).</summary>
internal enum SvgPaintPart : byte
{
    /// <summary>The fill of the geometry.</summary>
    Fill,

    /// <summary>The stroke of the geometry.</summary>
    Stroke,

    /// <summary>The markers at the vertices of the geometry.</summary>
    Markers,
}

/// <summary>
/// The order in which the three parts of a shape are painted (the <c>paint-order</c> property of SVG 2, FR-IMG-526): the parts that <c>paint-order</c> names
/// in the order it names them, then the parts it leaves out in the default order fill, stroke, markers.
/// </summary>
/// <param name="First">The part painted first.</param>
/// <param name="Second">The part painted second.</param>
/// <param name="Third">The part painted last, on top.</param>
internal readonly record struct SvgPaintOrder(SvgPaintPart First, SvgPaintPart Second, SvgPaintPart Third)
{
    /// <summary>Gets the order of <c>normal</c>: fill, stroke, markers (spec 14 section 6.9.6).</summary>
    internal static SvgPaintOrder Normal { get; } = new(SvgPaintPart.Fill, SvgPaintPart.Stroke, SvgPaintPart.Markers);

    /// <summary>Gets the part at a position.</summary>
    /// <param name="index">0, 1 or 2.</param>
    /// <returns>The part.</returns>
    internal SvgPaintPart this[int index] => index switch
    {
        0 => First,
        1 => Second,
        _ => Third,
    };

    /// <summary>Reads a <c>paint-order</c> value: <c>normal</c>, or one to three distinct keywords of <c>fill</c>, <c>stroke</c> and <c>markers</c>.</summary>
    /// <param name="value">The value, ASCII case ignored.</param>
    /// <returns>The order; <see cref="Normal"/> for <c>normal</c> and for a value that is not valid.</returns>
    internal static SvgPaintOrder Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        string[] keywords = value.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries);
        if (keywords.Length is 0 or > 3)
        {
            return Normal;
        }

        Span<SvgPaintPart> parts = stackalloc SvgPaintPart[3];
        int count = 0;
        foreach (string keyword in keywords)
        {
            SvgPaintPart part;
            if (keyword.Equals("fill", StringComparison.OrdinalIgnoreCase))
            {
                part = SvgPaintPart.Fill;
            }
            else if (keyword.Equals("stroke", StringComparison.OrdinalIgnoreCase))
            {
                part = SvgPaintPart.Stroke;
            }
            else if (keyword.Equals("markers", StringComparison.OrdinalIgnoreCase))
            {
                part = SvgPaintPart.Markers;
            }
            else
            {
                return Normal;
            }

            if (parts[..count].Contains(part))
            {
                return Normal;
            }

            parts[count++] = part;
        }

        // The parts that the value leaves out follow in the default order.
        foreach (SvgPaintPart part in (ReadOnlySpan<SvgPaintPart>)[SvgPaintPart.Fill, SvgPaintPart.Stroke, SvgPaintPart.Markers])
        {
            if (!parts[..count].Contains(part))
            {
                parts[count++] = part;
            }
        }

        return new SvgPaintOrder(parts[0], parts[1], parts[2]);
    }
}

/// <summary>
/// How an element is composited with what lies under it (spec 14 section 6.9.6, FR-IMG-524): its <c>opacity</c>, its
/// <c>mix-blend-mode</c> and its <c>isolation</c>.
/// </summary>
/// <param name="Opacity">The <c>opacity</c>, clamped to [0, 1].</param>
/// <param name="Blend">The blend mode of <c>mix-blend-mode</c>.</param>
/// <param name="Isolate">Whether <c>isolation</c> is <c>isolate</c>.</param>
internal readonly record struct SvgCompositing(float Opacity, BlendMode Blend, bool Isolate)
{

    /// <summary>Gets a value that tells whether nothing of the element can be seen: <c>opacity</c> is 0.</summary>
    internal bool IsInvisible => Opacity <= 0f;

    /// <summary>
    /// Gets a value that tells whether a group (a container or a <c>use</c>) needs a layer: opacity below 1, a blend mode or isolation
    /// (RR-IMG-010). Masks and filters, which also need one, are added by the tasks that implement them.
    /// </summary>
    internal bool NeedsGroupLayer => Opacity < 1f || Blend != BlendMode.Normal || Isolate;

    /// <summary>
    /// Gets the parameters of the layer. Every SVG layer is isolated: opacity below 1, a blend mode and <c>isolation: isolate</c> each make
    /// the element a stacking context of CSS Compositing and Blending 1, whose content blends only with itself.
    /// </summary>
    /// <returns>The layer parameters.</returns>
    internal LayerParams ToLayerParams()
    {
        return new LayerParams(Opacity, Blend, isolated: true);
    }
}

/// <summary>
/// What a paint server (<c>linearGradient</c>, <c>radialGradient</c>, <c>pattern</c>) is asked to create for one fill or stroke
/// (spec 14 section 6.9.7, task T14.06.06).
/// </summary>
/// <param name="Element">The shape that is painted.</param>
/// <param name="Style">The style of the shape.</param>
/// <param name="Server">The paint server element that the <c>url(…)</c> names.</param>
/// <param name="Part">The fill or the stroke.</param>
/// <param name="Geometry">The geometry of the shape in its user space, whose bounding box <c>objectBoundingBox</c> units refer to.</param>
/// <param name="Opacity">The alpha that multiplies the paint: <c>fill-opacity</c> or <c>stroke-opacity</c>, times <c>opacity</c> when it is folded into the paint.</param>
/// <param name="SpaceTransform">
/// The transform from the user space of the shape to the space of the drawing command: the identity, or for a stroke with
/// <c>vector-effect: non-scaling-stroke</c> the transform to the nearest viewport space. A paint transform is composed with it, so that
/// the paint stays where the user space puts it.
/// </param>
/// <param name="Builder">The builder that receives the drawing command; a pattern records its tile sub-list through it.</param>
/// <param name="Context">The length context of the shape, whose viewport percentages of the server's attributes refer to.</param>
/// <param name="Host">What the interpretation offers the server (cascade, limits, rendering of pattern content), or <see langword="null"/> when there is none.</param>
internal readonly record struct SvgPaintServerRequest(
    SvgElement Element,
    SvgStyle Style,
    SvgElement Server,
    SvgPaintPart Part,
    Path Geometry,
    float Opacity,
    Matrix3x2 SpaceTransform,
    DisplayListBuilder Builder,
    SvgLengthContext Context,
    ISvgPaintServerHost? Host);

/// <summary>Creates the display-list paints of SVG paint servers (task T14.06.06 implements it; spec 14 section 6.9.7, FR-IMG-511, FR-IMG-512).</summary>
internal interface ISvgPaintServerSource
{
    /// <summary>Creates the paint of a paint server for a fill or a stroke.</summary>
    /// <param name="request">The shape, the server and the opacity to fold into the paint.</param>
    /// <param name="paint">The paint, or <see langword="null"/> when the server paints nothing (for example <c>objectBoundingBox</c> units on a box of zero width).</param>
    /// <returns><see langword="true"/> when the server was handled; <see langword="false"/> when it is not usable, so that the fallback of the paint applies.</returns>
    bool TryCreatePaint(in SvgPaintServerRequest request, out Paint? paint);
}

/// <summary>Draws the markers of a shape (task T14.19.02 implements them; spec 14 section 4.21, FR-IMG-515); the painter calls it in the place that <c>paint-order</c> gives the markers.</summary>
internal interface ISvgMarkerSource
{
    /// <summary>Tells whether a shape has markers to draw, which counts them as a painted part when <c>opacity</c> is applied.</summary>
    /// <param name="element">The shape.</param>
    /// <param name="style">The style of the shape.</param>
    /// <param name="host">What the interpretation offers (document, cascade, limits, rendering of the content of a marker), or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when <see cref="DrawMarkers"/> draws something.</returns>
    bool HasMarkers(SvgElement element, SvgStyle style, ISvgPaintServerHost? host);

    /// <summary>Draws the markers of a shape in its user space.</summary>
    /// <param name="builder">The builder, whose current transform is the user space of the shape.</param>
    /// <param name="element">The shape.</param>
    /// <param name="style">The style of the shape.</param>
    /// <param name="geometry">The geometry of the shape.</param>
    /// <param name="context">The length context of the shape.</param>
    /// <param name="host">What the interpretation offers (document, cascade, limits, rendering of the content of a marker), or <see langword="null"/> when there is none.</param>
    void DrawMarkers(DisplayListBuilder builder, SvgElement element, SvgStyle style, Path geometry, in SvgLengthContext context, ISvgPaintServerHost? host);
}

/// <summary>
/// Paints SVG shapes into a display list (spec 14 section 6.9.6, FR-IMG-509, FR-IMG-510, FR-IMG-524, FR-IMG-526): the fill and stroke
/// properties with their SVG 1.1 defaults, <c>opacity</c> folded into the paint or turned into a layer, <c>mix-blend-mode</c>,
/// <c>paint-order</c> and <c>vector-effect: non-scaling-stroke</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paints.</b> <c>fill</c> (initial <c>black</c>) and <c>stroke</c> (initial <c>none</c>) are <c>none</c>, a colour with
/// <c>currentColor</c> resolved, or <c>url(#id)</c> with an optional fallback. A reference to a gradient or pattern goes to the
/// <see cref="ISvgPaintServerSource"/>; a reference that names nothing, names an element that is not a paint server, or that no source
/// handles uses the fallback, and is <c>none</c> without one (as SVG 2 and browsers do; SVG 1.1 called it an error). A paint server that no
/// source handles reports PS1410 once. The colour's alpha is multiplied by <c>fill-opacity</c> or <c>stroke-opacity</c>; a paint whose alpha
/// comes out as 0 paints nothing and is left out.
/// </para>
/// <para>
/// <b>Values.</b> Opacities are numbers or percentages clamped to [0, 1]; <c>stroke-width</c> and <c>stroke-dashoffset</c> are lengths or
/// percentages of the normalized diagonal of the viewport; <c>stroke-miterlimit</c> is a number of at least 1. A value that does not parse
/// is ignored as CSS ignores an invalid declaration: an inherited property takes the value of the parent, any other property its initial
/// value. A <c>stroke-width</c> of 0 paints no stroke.
/// </para>
/// <para>
/// <b>Dashes</b> (spec 14 section 6.9.6). <c>stroke-dasharray</c> is a list of lengths or percentages separated by commas and/or
/// whitespace. A list with a negative value is invalid (and ignored as above); a list of an odd count repeats to an even one; a list whose
/// sum is 0 means a solid stroke. A zero entry is kept as a length of a millionth of the pattern, because display-list dash entries are
/// positive (FR-DLS-013): a zero dash with round or square caps still draws its caps as a dot, and a zero gap joins its dashes.
/// </para>
/// <para>
/// <b>Opacity and layers.</b> <c>opacity</c> below 1 on a shape that paints only one part (fill or stroke, no markers) multiplies that
/// paint's alpha; with two or more parts, or with markers, the shape is drawn in a layer of that opacity, so that overlapping parts do
/// not show through each other. <c>mix-blend-mode</c> other than <c>normal</c> always draws the shape in a layer with the blend mode (and
/// the opacity). <c>isolation</c> has no visible effect on a single shape and makes no layer for it.
/// </para>
/// <para>
/// <b>Non-scaling stroke</b> (the <c>vector-effect</c> property of SVG 2). The stroke of a shape with <c>vector-effect: non-scaling-stroke</c> is computed in
/// the nearest viewport space, the space in which the nearest viewport's rectangle is laid out (for the root, the pixel space of the image),
/// so that no transform below that viewport scales, skews or rotates it: the geometry is transformed to that space and stroked under the
/// inverse transform, which cancels the transforms in between. The fill is not affected.
/// </para>
/// <para>An instance belongs to one interpretation and is not safe for concurrent use.</para>
/// </remarks>
internal sealed class SvgPainter
{
    private const string PaintServerKey = "paint-server ";

    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly SvgDocument _document;
    private readonly DiagnosticsReporter? _reporter;
    private readonly ISvgPaintServerSource? _servers;
    private readonly ISvgMarkerSource? _markers;
    private readonly ISvgPaintServerHost? _host;

    /// <summary>Initializes the painter of one interpretation.</summary>
    /// <param name="document">The document whose <c>url(#id)</c> references are resolved.</param>
    /// <param name="reporter">The reporter that receives PS1410, or <see langword="null"/>.</param>
    /// <param name="servers">The source of gradient and pattern paints, or <see langword="null"/> while there is none.</param>
    /// <param name="markers">The source of markers, or <see langword="null"/> while there is none.</param>
    /// <param name="host">What the paint servers need from the interpretation, or <see langword="null"/> when they are not used.</param>
    internal SvgPainter(SvgDocument document, DiagnosticsReporter? reporter, ISvgPaintServerSource? servers = null, ISvgMarkerSource? markers = null, ISvgPaintServerHost? host = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _reporter = reporter;
        _servers = servers;
        _markers = markers;
        _host = host;
    }

    private delegate bool ValueParser<T>(string text, out T value);

    /// <summary>Tells whether an element's <c>display</c> is <c>none</c>, which removes it and its subtree from rendering (spec 14 section 6.9.1).</summary>
    /// <param name="style">The style of the element.</param>
    /// <returns><see langword="true"/> for <c>display: none</c>.</returns>
    internal static bool IsDisplayNone(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.GetValue(CssProperty.Display).AsSpan().Trim().Equals("none", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Tells whether a graphics element is visible: <c>visibility</c> is neither <c>hidden</c> nor <c>collapse</c> (spec 14 section 6.9.1).</summary>
    /// <param name="style">The style of the element.</param>
    /// <returns><see langword="true"/> when the element paints.</returns>
    internal static bool IsVisible(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.GetValue(CssProperty.Visibility) is not ("hidden" or "collapse");
    }

    /// <summary>Gets how an element is composited: <c>opacity</c>, <c>mix-blend-mode</c> and <c>isolation</c> (FR-IMG-524).</summary>
    /// <param name="style">The style of the element.</param>
    /// <returns>The compositing.</returns>
    internal static SvgCompositing GetCompositing(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        float opacity = GetOpacity(style, CssProperty.Opacity);
        BlendMode blend = GetBlendMode(style.GetValue(CssProperty.MixBlendMode));
        bool isolate = style.GetValue(CssProperty.Isolation) == "isolate";
        return new SvgCompositing(opacity, blend, isolate);
    }

    /// <summary>Maps a <c>mix-blend-mode</c> keyword to the blend mode of the display list (CSS Compositing and Blending 1, FR-DLS-042).</summary>
    /// <param name="value">The keyword in lowercase.</param>
    /// <returns>The blend mode; <see cref="BlendMode.Normal"/> for <c>normal</c> and any other value.</returns>
    internal static BlendMode GetBlendMode(string value)
    {
        return value switch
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

    /// <summary>Gets an opacity property (<c>opacity</c>, <c>fill-opacity</c>, <c>stroke-opacity</c>) as a number in [0, 1].</summary>
    /// <param name="style">The style of the element.</param>
    /// <param name="property">The property.</param>
    /// <returns>The opacity.</returns>
    internal static float GetOpacity(SvgStyle style, CssProperty property)
    {
        ArgumentNullException.ThrowIfNull(style);
        return (float)ResolveValid<double>(style, property, TryParseAlpha, 1.0);
    }

    /// <summary>Gets the order of the parts of a shape from <c>paint-order</c> (FR-IMG-526).</summary>
    /// <param name="style">The style of the shape.</param>
    /// <returns>The order.</returns>
    internal static SvgPaintOrder GetPaintOrder(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return SvgPaintOrder.Parse(style.GetValue(CssProperty.PaintOrder));
    }

    /// <summary>Tells whether a shape strokes with <c>vector-effect: non-scaling-stroke</c> (FR-IMG-526).</summary>
    /// <param name="style">The style of the shape.</param>
    /// <returns><see langword="true"/> for a non-scaling stroke.</returns>
    internal static bool IsNonScalingStroke(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.GetValue(CssProperty.VectorEffect) == "non-scaling-stroke";
    }

    /// <summary>Gets the fill rule of <c>fill-rule</c>.</summary>
    /// <param name="style">The style of the shape.</param>
    /// <returns><see cref="FillRule.EvenOdd"/> for <c>evenodd</c>, otherwise <see cref="FillRule.NonZero"/>.</returns>
    internal static FillRule GetFillRule(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.GetValue(CssProperty.FillRule) == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;
    }

    /// <summary>Gets the <c>stroke-width</c> of a shape in user units, whether or not it is stroked: markers scale by it (FR-IMG-515).</summary>
    /// <param name="style">The style of the shape.</param>
    /// <param name="context">The length context of the shape.</param>
    /// <returns>The width; the initial value 1 for a value that does not parse or is negative.</returns>
    internal static double GetStrokeWidth(SvgStyle style, in SvgLengthContext context)
    {
        ArgumentNullException.ThrowIfNull(style);
        SvgLength widthLength = ResolveValid<SvgLength>(style, CssProperty.StrokeWidth, TryParseNonNegativeLength, new SvgLength(1.0, SvgLengthUnit.None));
        return context.Resolve(widthLength, SvgLengthAxis.Other);
    }

    /// <summary>
    /// Gets the stroke style of a shape (FR-IMG-509): <c>stroke-width</c>, <c>stroke-linecap</c>, <c>stroke-linejoin</c>,
    /// <c>stroke-miterlimit</c>, <c>stroke-dasharray</c> and <c>stroke-dashoffset</c>, with dashes normalized (spec 14 section 6.9.6).
    /// </summary>
    /// <param name="style">The style of the shape.</param>
    /// <param name="context">The length context of the shape.</param>
    /// <returns>The style, or <see langword="null"/> when the width is 0 (no stroke is painted) or a value does not fit the display list.</returns>
    internal static StrokeStyle? GetStrokeStyle(SvgStyle style, in SvgLengthContext context)
    {
        ArgumentNullException.ThrowIfNull(style);
        float width = (float)GetStrokeWidth(style, context);
        if (!(width > 0f) || !float.IsFinite(width))
        {
            return null;
        }

        StrokeCap cap = style.GetValue(CssProperty.StrokeLinecap) switch
        {
            "round" => StrokeCap.Round,
            "square" => StrokeCap.Square,
            _ => StrokeCap.Flat,
        };
        StrokeJoin join = style.GetValue(CssProperty.StrokeLinejoin) switch
        {
            "round" => StrokeJoin.Round,
            "bevel" => StrokeJoin.Bevel,
            _ => StrokeJoin.Miter,
        };
        float miterLimit = (float)ResolveValid<double>(style, CssProperty.StrokeMiterlimit, TryParseMiterLimit, 4.0);
        float[] dashes = GetDashArray(style, context);
        float offset = 0f;
        if (dashes.Length > 0)
        {
            SvgLength offsetLength = ResolveValid<SvgLength>(style, CssProperty.StrokeDashoffset, TryParseLength, default);
            offset = (float)context.Resolve(offsetLength, SvgLengthAxis.Other);
            if (!float.IsFinite(offset))
            {
                offset = 0f;
            }
        }

        if (!float.IsFinite(miterLimit) || miterLimit < 1f)
        {
            miterLimit = 4f;
        }

        return new StrokeStyle(width, cap, join, miterLimit, dashes, offset, capsOnDashes: true);
    }

    /// <summary>
    /// Gets the normalized dash pattern of <c>stroke-dasharray</c> (spec 14 section 6.9.6): an even number of positive lengths in user units,
    /// or empty for a solid stroke (<c>none</c>, a sum of 0, or a pattern that does not fit the display list).
    /// </summary>
    /// <param name="style">The style of the shape.</param>
    /// <param name="context">The length context of the shape, for units and percentages.</param>
    /// <returns>The dash and gap lengths, starting with a dash.</returns>
    internal static float[] GetDashArray(SvgStyle style, in SvgLengthContext context)
    {
        ArgumentNullException.ThrowIfNull(style);
        SvgLength[]? list = ResolveValid<SvgLength[]?>(style, CssProperty.StrokeDasharray, TryParseDashArray, null);
        if (list is null || list.Length == 0)
        {
            return [];
        }

        int count = list.Length % 2 == 0 ? list.Length : list.Length * 2;
        double[] values = new double[count];
        double total = 0.0;
        for (int i = 0; i < count; i++)
        {
            double value = context.Resolve(list[i % list.Length], SvgLengthAxis.Other);
            if (!double.IsFinite(value) || value < 0.0)
            {
                return [];
            }

            values[i] = value;
            total += value;
        }

        // A pattern far beyond any drawing (above 1e30) is solid too, so that its sum in single precision stays finite (FR-DLS-013).
        if (!(total > 0.0) || !(total <= 1e30))
        {
            return [];
        }

        // Display-list dash entries are positive: a zero entry becomes a millionth of the pattern, which draws the caps of a zero dash
        // and leaves no visible break for a zero gap.
        float epsilon = Math.Max((float)(total * 1e-6), 1e-30f);
        float[] dashes = new float[count];
        for (int i = 0; i < count; i++)
        {
            float value = (float)values[i];
            dashes[i] = value > 0f ? value : epsilon;
        }

        return dashes;
    }

    /// <summary>
    /// Paints a shape (spec 14 section 6.9.6): its fill, stroke and markers in the order of <c>paint-order</c>, with <c>opacity</c> folded
    /// into the one painted part or applied through a layer, and with <c>mix-blend-mode</c> through a layer. Nothing is drawn for a shape
    /// that is not visible, has <c>opacity</c> 0 or paints no part.
    /// </summary>
    /// <param name="builder">The builder, whose current transform is the user space of the shape.</param>
    /// <param name="element">The shape.</param>
    /// <param name="style">The style of the shape.</param>
    /// <param name="geometry">The geometry in the user space of the shape.</param>
    /// <param name="context">The length context of the shape.</param>
    /// <param name="userToViewport">The transform from the user space of the shape to the nearest viewport space, for <c>non-scaling-stroke</c>.</param>
    /// <param name="compositingApplied">Whether a layer that the caller opened (for a clip path or mask, task T14.06.07) already applies the opacity, blend mode and isolation of the shape, so that they are not applied again.</param>
    internal void PaintShape(DisplayListBuilder builder, SvgElement element, SvgStyle style, Path geometry, in SvgLengthContext context, Matrix3x2 userToViewport, bool compositingApplied = false)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(geometry);
        if (!IsVisible(style))
        {
            return;
        }

        SvgCompositing compositing = GetCompositing(style);
        if (compositing.IsInvisible)
        {
            return;
        }

        if (compositingApplied)
        {
            compositing = new SvgCompositing(1f, BlendMode.Normal, false);
        }

        StrokeStyle? stroke = GetStrokeStyle(style, context);
        Matrix3x2 strokeSpace = Matrix3x2.Identity;
        Matrix3x2 strokeInverse = Matrix3x2.Identity;
        bool nonScaling = false;
        if (stroke is not null && IsNonScalingStroke(style) && !userToViewport.IsIdentity
            && Matrix3x2.Invert(userToViewport, out strokeInverse) && IsFinite(strokeInverse))
        {
            nonScaling = true;
            strokeSpace = userToViewport;
        }

        Paint? fill = ResolvePaint(element, style, SvgPaintPart.Fill, geometry, 1f, Matrix3x2.Identity, builder, context);
        Paint? strokePaint = stroke is null ? null : ResolvePaint(element, style, SvgPaintPart.Stroke, geometry, 1f, strokeSpace, builder, context);
        bool markers = _markers is not null && _markers.HasMarkers(element, style, _host);
        int parts = (fill is null ? 0 : 1) + (strokePaint is null ? 0 : 1) + (markers ? 1 : 0);
        if (parts == 0)
        {
            return;
        }

        bool layer = compositing.Blend != BlendMode.Normal || (compositing.Opacity < 1f && (parts > 1 || markers));
        if (!layer && compositing.Opacity < 1f)
        {
            // One painted part: opacity multiplies its alpha (spec 14 section 6.9.6).
            if (fill is not null)
            {
                fill = ResolvePaint(element, style, SvgPaintPart.Fill, geometry, compositing.Opacity, Matrix3x2.Identity, builder, context);
            }
            else
            {
                strokePaint = ResolvePaint(element, style, SvgPaintPart.Stroke, geometry, compositing.Opacity, strokeSpace, builder, context);
            }
        }

        if (layer)
        {
            builder.PushLayer(compositing.ToLayerParams());
        }

        SvgPaintOrder order = GetPaintOrder(style);
        for (int i = 0; i < 3; i++)
        {
            switch (order[i])
            {
                case SvgPaintPart.Fill when fill is not null:
                    builder.FillPath(builder.AddPath(geometry), builder.AddPaint(fill), GetFillRule(style));
                    break;
                case SvgPaintPart.Stroke when strokePaint is not null:
                    DrawStroke(builder, geometry, stroke!, strokePaint, nonScaling, strokeSpace, strokeInverse);
                    break;
                case SvgPaintPart.Markers when markers:
                    _markers!.DrawMarkers(builder, element, style, geometry, context, _host);
                    break;
            }
        }

        if (layer)
        {
            builder.PopLayer();
        }
    }

    /// <summary>
    /// Paints laid-out text (spec 14 section 6.9.9): the glyphs of each part with the fill and stroke of the element that owns them, in
    /// <c>paint-order</c>, and the lines of text decorations as rectangles that take the paint of the element that declared them.
    /// Paint servers refer to the box of the whole text. <c>opacity</c> and <c>mix-blend-mode</c> of the <c>text</c> element apply to the
    /// text as a group.
    /// </summary>
    /// <param name="builder">The builder, whose current transform is the user space of the <c>text</c> element.</param>
    /// <param name="element">The <c>text</c> element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="layout">The laid-out text.</param>
    /// <param name="context">The length context of the element.</param>
    /// <param name="userToViewport">The transform from the user space of the element to the nearest viewport space.</param>
    /// <param name="compositingApplied">Whether a layer of a clip path or mask already applies the opacity, blend mode and isolation.</param>
    internal void PaintText(DisplayListBuilder builder, SvgElement element, SvgStyle style, SvgTextLayoutResult layout, in SvgLengthContext context, Matrix3x2 userToViewport, bool compositingApplied = false)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(layout);
        SvgCompositing compositing = GetCompositing(style);
        if (compositing.IsInvisible)
        {
            return;
        }

        bool layer = !compositingApplied && compositing.NeedsGroupLayer;
        if (layer)
        {
            builder.PushLayer(compositing.ToLayerParams());
        }

        RectangleF box = layout.Bounds;
        var boxPath = new PathBuilder()
            .MoveTo(new Vector2(box.X, box.Y))
            .LineTo(new Vector2(box.X + box.Width, box.Y))
            .LineTo(new Vector2(box.X + box.Width, box.Y + box.Height))
            .LineTo(new Vector2(box.X, box.Y + box.Height))
            .Close()
            .ToPath();
        foreach (SvgTextDraw draw in layout.Draws)
        {
            if (!IsVisible(draw.Style))
            {
                continue;
            }

            var drawContext = SvgLengthContext.ForElement(draw.Style, context.ViewportWidth, context.ViewportHeight);
            if (draw.Run is { } run)
            {
                PaintGlyphs(builder, draw, run, boxPath, drawContext);
            }
            else if (draw.Rectangle is { } rectangle)
            {
                PaintShape(builder, draw.Owner, draw.Style, rectangle, drawContext, userToViewport, compositingApplied: true);
            }
        }

        if (layer)
        {
            builder.PopLayer();
        }
    }

    private void PaintGlyphs(DisplayListBuilder builder, SvgTextDraw draw, GlyphRun run, Path box, in SvgLengthContext context)
    {
        StrokeStyle? stroke = GetStrokeStyle(draw.Style, context);
        Paint? fill = ResolvePaint(draw.Owner, draw.Style, SvgPaintPart.Fill, box, 1f, Matrix3x2.Identity, builder, context);
        Paint? strokePaint = stroke is null ? null : ResolvePaint(draw.Owner, draw.Style, SvgPaintPart.Stroke, box, 1f, Matrix3x2.Identity, builder, context);
        if (fill is null && strokePaint is null)
        {
            return;
        }

        bool rotated = !draw.Transform.IsIdentity;
        if (rotated)
        {
            builder.PushTransform(draw.Transform);
        }

        GlyphRunId runId = builder.AddGlyphRun(run);
        PaintId? fillId = fill is null ? null : builder.AddPaint(fill);
        StrokeId? strokeId = strokePaint is null ? null : builder.AddStroke(stroke!);
        PaintId? strokePaintId = strokePaint is null ? null : builder.AddPaint(strokePaint);
        if (fill is not null && strokePaint is not null && IsStrokeFirst(GetPaintOrder(draw.Style)))
        {
            builder.DrawGlyphRun(runId, null, strokeId, strokePaintId);
            builder.DrawGlyphRun(runId, fillId);
        }
        else
        {
            builder.DrawGlyphRun(runId, fillId, strokeId, strokePaintId);
        }

        if (rotated)
        {
            builder.PopTransform();
        }
    }

    private static bool IsStrokeFirst(SvgPaintOrder order)
    {
        for (int i = 0; i < 3; i++)
        {
            if (order[i] == SvgPaintPart.Fill)
            {
                return false;
            }

            if (order[i] == SvgPaintPart.Stroke)
            {
                return true;
            }
        }

        return false;
    }
    /// <summary>Resolves the fill or stroke paint of a shape (FR-IMG-510) with its alpha: <c>fill-opacity</c> or <c>stroke-opacity</c> times <paramref name="opacity"/>.</summary>
    /// <param name="element">The shape.</param>
    /// <param name="style">The style of the shape.</param>
    /// <param name="part">The fill or the stroke.</param>
    /// <param name="geometry">The geometry of the shape, for paint servers.</param>
    /// <param name="opacity">The element opacity folded into the paint, or 1.</param>
    /// <param name="spaceTransform">The transform from the user space to the space of the drawing command, for paint servers.</param>
    /// <param name="builder">The builder that receives the drawing command, for paint servers that record resources.</param>
    /// <param name="context">The length context of the shape, for paint servers.</param>
    /// <returns>The paint, or <see langword="null"/> when the part paints nothing.</returns>
    internal Paint? ResolvePaint(SvgElement element, SvgStyle style, SvgPaintPart part, Path geometry, float opacity, Matrix3x2 spaceTransform, DisplayListBuilder builder, SvgLengthContext context)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(builder);
        bool isFill = part == SvgPaintPart.Fill;
        float alpha = GetOpacity(style, isFill ? CssProperty.FillOpacity : CssProperty.StrokeOpacity) * opacity;
        if (!(alpha > 0f))
        {
            return null;
        }

        CssPaint paint = style.GetPaint(isFill ? CssProperty.Fill : CssProperty.Stroke);
        switch (paint.Kind)
        {
            case CssPaintKind.Color:
                return CreateSolid(paint.Color.Value, alpha);
            case CssPaintKind.Reference:
                if (FindPaintServer(paint.Reference) is { } server)
                {
                    if (_servers is not null)
                    {
                        var request = new SvgPaintServerRequest(element, style, server, part, geometry, alpha, spaceTransform, builder, context, _host);
                        if (_servers.TryCreatePaint(request, out Paint? created))
                        {
                            return created;
                        }
                    }
                    else
                    {
                        ReportIgnored(PaintServerKey + server.Name);
                    }
                }

                return paint.HasFallback && paint.FallbackKind == CssPaintKind.Color ? CreateSolid(paint.Color.Value, alpha) : null;
            default:
                return null;
        }
    }

    private static SolidPaint? CreateSolid(ColorF color, float alpha)
    {
        float a = color.A * alpha;
        return a > 0f && float.IsFinite(a) ? new SolidPaint(color with { A = Math.Min(a, 1f) }) : null;
    }

    private static void DrawStroke(DisplayListBuilder builder, Path geometry, StrokeStyle stroke, Paint paint, bool nonScaling, Matrix3x2 strokeSpace, Matrix3x2 strokeInverse)
    {
        if (!nonScaling)
        {
            builder.StrokePath(builder.AddPath(geometry), builder.AddStroke(stroke), builder.AddPaint(paint));
            return;
        }

        // The geometry in the nearest viewport space, stroked under the inverse transform, which brings the builder back to that space.
        Path transformed;
        try
        {
            transformed = PathTransform.Transform(geometry, strokeSpace);
        }
        catch (ArgumentException)
        {
            return;
        }

        if (!IsFinite(Matrix3x2.Multiply(strokeInverse, builder.CurrentTransform)))
        {
            return;
        }

        builder.PushTransform(strokeInverse);
        builder.StrokePath(builder.AddPath(transformed), builder.AddStroke(stroke), builder.AddPaint(paint));
        builder.PopTransform();
    }

    private static bool IsFinite(in Matrix3x2 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
            && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    // The value of a property with invalid values ignored, as CSS ignores an invalid declaration: an inherited property takes the value of
    // the parent of the style that declared the invalid value, any other property its initial value.
    private static T ResolveValid<T>(SvgStyle style, CssProperty property, ValueParser<T> parse, T fallback)
    {
        bool inherited = CssProperties.IsInherited(property);
        SvgStyle? current = style;
        while (current is not null)
        {
            SvgPropertyValue value = current.Resolve(property);
            if (parse(value.Value, out T result))
            {
                return result;
            }

            if (value.Source is null || !inherited)
            {
                break;
            }

            current = value.Source.Parent;
        }

        return parse(CssProperties.GetInitialValue(property), out T initial) ? initial : fallback;
    }

    // <alpha-value>: a number or a percentage, clamped to [0, 1] (the alpha-value of CSS Color 4, which SVG 2 opacities take).
    private static bool TryParseAlpha(string text, out double value)
    {
        ReadOnlySpan<char> span = text.AsSpan();
        int position = 0;
        SvgNumber.SkipWhitespace(span, ref position);
        if (!SvgNumber.TryRead(span, ref position, out value))
        {
            return false;
        }

        if (position < span.Length && span[position] == '%')
        {
            value /= 100.0;
            position++;
        }

        SvgNumber.SkipWhitespace(span, ref position);
        if (position != span.Length)
        {
            value = 0.0;
            return false;
        }

        value = Math.Clamp(value, 0.0, 1.0);
        return true;
    }

    private static bool TryParseMiterLimit(string text, out double value)
    {
        ReadOnlySpan<char> span = text.AsSpan();
        int position = 0;
        SvgNumber.SkipWhitespace(span, ref position);
        bool ok = SvgNumber.TryRead(span, ref position, out value);
        SvgNumber.SkipWhitespace(span, ref position);
        return ok && position == span.Length && value >= 1.0;
    }

    private static bool TryParseLength(string text, out SvgLength length)
    {
        return SvgLength.TryParse(text, out length);
    }

    private static bool TryParseNonNegativeLength(string text, out SvgLength length)
    {
        return SvgLength.TryParse(text, out length) && length.Value >= 0.0;
    }

    // none | <length-percentage>#, the separator being commas and/or whitespace (SVG 1.1 section 11.4); a negative value invalidates the list.
    private static bool TryParseDashArray(string text, out SvgLength[]? list)
    {
        list = null;
        ReadOnlySpan<char> span = text.AsSpan();
        if (span.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            list = [];
            return true;
        }

        int position = 0;
        SvgNumber.SkipWhitespace(span, ref position);
        var lengths = new List<SvgLength>();
        while (position < span.Length)
        {
            if (!SvgLength.TryRead(span, ref position, out SvgLength length) || length.Value < 0.0)
            {
                return false;
            }

            lengths.Add(length);
            bool comma = SvgNumber.SkipSeparator(span, ref position);
            if (comma && position == span.Length)
            {
                return false;
            }
        }

        if (lengths.Count == 0)
        {
            return false;
        }

        list = [.. lengths];
        return true;
    }

    private SvgElement? FindPaintServer(string? reference)
    {
        if (reference is null)
        {
            return null;
        }

        string href = reference.Trim();
        if (href.Length < 2 || href[0] != '#')
        {
            return null;
        }

        string id = href.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(href[1..]) : href[1..];
        return _document.GetElementById(id) is { Name: "linearGradient" or "radialGradient" or "pattern" } server ? server : null;
    }

    private void ReportIgnored(string key)
    {
        if (_reporter is not null && _reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            _reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: key);
        }
    }
}
