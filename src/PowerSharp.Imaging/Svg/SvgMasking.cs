// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Svg;

/// <summary>Renders the content of a container element into a builder with the machinery of the interpretation (the render tree), for the content of a <c>mask</c>.</summary>
internal interface ISvgContentRenderer
{
    /// <summary>Renders the child elements of a container, as the interpreter renders the children of a group.</summary>
    /// <param name="target">The builder, usually of a sub-list, whose current transform is the user space of the content.</param>
    /// <param name="container">The element whose children are rendered, for example a <c>mask</c>.</param>
    /// <param name="containerStyle">The style of the container, from which the children inherit.</param>
    /// <param name="viewportWidth">The width that percentages in the content refer to.</param>
    /// <param name="viewportHeight">The height that percentages in the content refer to.</param>
    /// <param name="userToViewport">The transform from the user space of the content to the nearest viewport space, for non-scaling strokes.</param>
    /// <param name="depth">The nesting depth of the first child, which counts against <c>MaxSvgDepth</c>.</param>
    void RenderChildren(DisplayListBuilder target, SvgElement container, SvgStyle containerStyle, double viewportWidth, double viewportHeight, Matrix3x2 userToViewport, int depth);
}

/// <summary>How the creation of the soft mask of a <c>mask</c> element ended.</summary>
internal enum SvgMaskStatus : byte
{
    /// <summary>The mask is not usable (a cycle or a limit): the property is treated as <c>none</c>.</summary>
    Ignored,

    /// <summary>The mask hides everything (an <c>objectBoundingBox</c> unit on an element without a box, an empty region): the element is not rendered.</summary>
    NotRendered,

    /// <summary>The soft mask was created.</summary>
    Created,
}

/// <summary>
/// Creates the soft masks of <c>mask</c> elements (spec 14 section 6.9.8, FR-IMG-514): <c>maskUnits</c>, <c>maskContentUnits</c>, the
/// mask region, luminance masks and <c>mask-type: alpha</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Region.</b> The mask region is <c>x</c>, <c>y</c>, <c>width</c>, <c>height</c>, by default −10%, −10%, 120%, 120%. With
/// <c>objectBoundingBox</c> units (the default of <c>maskUnits</c>) the numbers are fractions of the bounding box of the masked
/// element, a percentage being its hundredth part; with <c>userSpaceOnUse</c> they are lengths in the user space of the masked element.
/// Content outside the region is transparent. With <c>objectBoundingBox</c> units, or content units, and no box with a width and a
/// height (the masked element has no geometry, or a line), or with a region without width or height, nothing of the masked element is
/// visible, and it is not rendered. <c>maskContentUnits</c> <c>objectBoundingBox</c> maps the content with [w, 0, 0, h, x, y].
/// </para>
/// <para>
/// <b>Content.</b> The children of the <c>mask</c> are rendered by the interpreter into a sub-list in the user space of the masked
/// element (the soft mask of a layer is drawn in the space where the layer starts), clipped to the region and, where the
/// <c>mask</c> has its own <c>mask</c> property, inside a layer with that mask. The sub-list is the soft mask of a layer that the
/// masked element is drawn in, so the element is multiplied by the mask. Equal masks (same element, region, box, viewport and
/// transform) are built once.
/// </para>
/// <para>
/// <b>Luminance.</b> <c>mask-type: luminance</c> (the default; the <c>mask-type</c> property is SVG 2) makes a luminosity soft mask
/// on an opaque black backdrop, so a value is the luminance of the content times its alpha; <c>alpha</c> makes an alpha soft mask. The
/// coefficients 0.2125, 0.7154 and 0.0721 of spec 14 section 6.9.8 are those of the backend's luminosity computation, which the
/// display list does not carry. With <c>color-interpolation: linearRGB</c> on the <c>mask</c> the luminance is taken of the linearized
/// colours; the soft mask applies the sRGB-to-linear function to the luminosity as a transfer table, which is exact for grey content and
/// an approximation for coloured content.
/// </para>
/// <para>
/// <b>Errors.</b> A reference to something that is not a <c>mask</c> is ignored. A cycle (a <c>mask</c> whose content or <c>mask</c>
/// property uses the mask again) reports PS1411 and ignores the reference. Nested masks are bounded by <see cref="SvgNesting.Max"/> (PS1416;
/// the masked element is then not rendered).
/// </para>
/// </remarks>
internal sealed class SvgMasking
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private static readonly SvgLength s_defaultOrigin = new(-10.0, SvgLengthUnit.Percent);

    private static readonly SvgLength s_defaultSize = new(120.0, SvgLengthUnit.Percent);

    private static readonly ColorF s_blackBackdrop = new(0f, 0f, 0f, 1f);

    private static readonly byte[] s_linearTable = CreateLinearTable();

    private readonly SvgDocument _document;
    private readonly Cascade _cascade;
    private readonly DiagnosticsReporter _reporter;
    private readonly ISvgContentRenderer _renderer;
    private readonly SvgNesting _nesting;
    private readonly HashSet<SvgElement> _active = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<MaskKey, SoftMask> _cache = [];

    /// <summary>Initializes the masking of one interpretation.</summary>
    /// <param name="document">The document, whose <c>mask</c> references are looked up by <c>id</c>.</param>
    /// <param name="cascade">The cascade of the document.</param>
    /// <param name="reporter">The reporter that receives PS1410 and PS1411.</param>
    /// <param name="renderer">The renderer of the content of a mask.</param>
    /// <param name="nesting">The nesting of mask sub-lists.</param>
    internal SvgMasking(SvgDocument document, Cascade cascade, DiagnosticsReporter reporter, ISvgContentRenderer renderer, SvgNesting nesting)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cascade);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(nesting);
        _document = document;
        _cascade = cascade;
        _reporter = reporter;
        _renderer = renderer;
        _nesting = nesting;
    }

    /// <summary>Gets the transfer table that maps the luminosity of sRGB values to the luminance of linearized colours (<c>color-interpolation: linearRGB</c>).</summary>
    internal static ReadOnlySpan<byte> LinearRgbTable => s_linearTable;

    /// <summary>Creates the soft mask of the <c>mask</c> property of an element.</summary>
    /// <param name="style">The style of the masked element.</param>
    /// <param name="bounds">Gets the object bounding box of the masked element in its user space, computed when asked; the result is <see langword="null"/> when it has none.</param>
    /// <param name="viewportWidth">The width that percentages refer to.</param>
    /// <param name="viewportHeight">The height that percentages refer to.</param>
    /// <param name="userToViewport">The transform from the user space of the masked element to the nearest viewport space.</param>
    /// <param name="depth">The nesting depth of the masked element.</param>
    /// <param name="builder">The builder that the layer is pushed on; its sub-lists hold the mask.</param>
    /// <param name="softMask">The soft mask when the result is <see cref="SvgMaskStatus.Created"/>.</param>
    /// <returns>How it ended; <see cref="SvgMaskStatus.Ignored"/> also when the value is <c>none</c> or does not name a <c>mask</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and the limits are strict.</exception>
    internal SvgMaskStatus TryCreate(
        SvgStyle style,
        Func<RectangleF?> bounds,
        double viewportWidth,
        double viewportHeight,
        Matrix3x2 userToViewport,
        int depth,
        DisplayListBuilder builder,
        out SoftMask? softMask)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(bounds);
        ArgumentNullException.ThrowIfNull(builder);
        softMask = null;
        switch (SvgReferences.Parse(style.GetValue(CssProperty.Mask), out string id))
        {
            case SvgReferenceKind.None:
                return SvgMaskStatus.Ignored;
            case SvgReferenceKind.Unsupported:
                ReportIgnored("mask value");
                return SvgMaskStatus.Ignored;
            default:
                return _document.GetElementById(id) is { Name: "mask" } mask
                    ? Create(mask, bounds, viewportWidth, viewportHeight, userToViewport, depth, builder, out softMask)
                    : SvgMaskStatus.Ignored;
        }
    }

    /// <summary>
    /// Builds the table that applies the sRGB-to-linear function to a luminosity value: entry <c>i</c> is the 8-bit value of the
    /// linearized <c>i / 255</c>.
    /// </summary>
    /// <returns>The 256 entries.</returns>
    internal static byte[] CreateLinearTable()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < table.Length; i++)
        {
            double linear = SrgbTransfer.Decode(i / 255.0);
            table[i] = (byte)Math.Clamp((int)Math.Floor((linear * 255.0) + 0.5), 0, 255);
        }

        return table;
    }

    private static SvgLengthContext ContextOf(SvgStyle style, double width, double height)
    {
        return SvgLengthContext.ForElement(style, width, height);
    }

    private static bool IsFinite(in Matrix3x2 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
            && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    // A paint-server length (spec 14 section 6.9.7 reads them alike): objectBoundingBox units take a number or a percentage as a fraction.
    private static double ReadLength(string? text, SvgLength fallback, SvgLengthAxis axis, bool boundingBoxUnits, in SvgLengthContext context)
    {
        SvgLength length = text is not null && SvgLength.TryParse(text, out SvgLength parsed) ? parsed : fallback;
        if (boundingBoxUnits)
        {
            return length.Unit == SvgLengthUnit.Percent ? length.Value / 100.0 : length.Value;
        }

        return context.Resolve(length, axis);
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

    private SvgMaskStatus Create(
        SvgElement mask,
        Func<RectangleF?> bounds,
        double viewportWidth,
        double viewportHeight,
        Matrix3x2 userToViewport,
        int depth,
        DisplayListBuilder builder,
        out SoftMask? softMask)
    {
        softMask = null;
        if (!_active.Add(mask))
        {
            ReportCycle(mask.Id ?? "mask");
            return SvgMaskStatus.Ignored;
        }

        try
        {
            return CreateCore(mask, bounds, viewportWidth, viewportHeight, userToViewport, depth, builder, out softMask);
        }
        finally
        {
            _active.Remove(mask);
        }
    }

    private SvgMaskStatus CreateCore(
        SvgElement mask,
        Func<RectangleF?> bounds,
        double viewportWidth,
        double viewportHeight,
        Matrix3x2 userToViewport,
        int depth,
        DisplayListBuilder builder,
        out SoftMask? softMask)
    {
        softMask = null;
        SvgStyle style = _cascade.GetStyle(mask);
        SvgLengthContext context = ContextOf(style, viewportWidth, viewportHeight);
        bool regionInBox = !string.Equals(mask.GetAttribute("maskUnits")?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        bool contentInBox = string.Equals(mask.GetAttribute("maskContentUnits")?.Trim(), "objectBoundingBox", StringComparison.Ordinal);
        RectangleF box = default;
        if (regionInBox || contentInBox)
        {
            if (bounds() is not { Width: > 0f, Height: > 0f } found)
            {
                return SvgMaskStatus.NotRendered;
            }

            box = found;
        }

        double x = ReadLength(mask.GetAttribute("x"), s_defaultOrigin, SvgLengthAxis.X, regionInBox, context);
        double y = ReadLength(mask.GetAttribute("y"), s_defaultOrigin, SvgLengthAxis.Y, regionInBox, context);
        double width = ReadLength(mask.GetAttribute("width"), s_defaultSize, SvgLengthAxis.X, regionInBox, context);
        double height = ReadLength(mask.GetAttribute("height"), s_defaultSize, SvgLengthAxis.Y, regionInBox, context);
        if (regionInBox)
        {
            x = box.X + (x * box.Width);
            y = box.Y + (y * box.Height);
            width *= box.Width;
            height *= box.Height;
        }

        var region = new RectangleF((float)x, (float)y, (float)width, (float)height);
        if (!region.IsFinite || !(region.Width > 0f) || !(region.Height > 0f))
        {
            return SvgMaskStatus.NotRendered;
        }

        Matrix3x2 content = contentInBox ? new Matrix3x2(box.Width, 0f, 0f, box.Height, box.X, box.Y) : Matrix3x2.Identity;
        if (!IsFinite(content) || !IsFinite(content * userToViewport))
        {
            return SvgMaskStatus.NotRendered;
        }

        // A mask that has a mask of its own may depend on the box of the masked element in ways the key does not hold, so it is not shared.
        bool shareable = SvgReferences.Parse(style.GetValue(CssProperty.Mask), out _) == SvgReferenceKind.None;
        var key = new MaskKey(mask, region, contentInBox ? box : default, viewportWidth, viewportHeight, userToViewport);
        if (shareable && _cache.TryGetValue(key, out SoftMask? cached))
        {
            softMask = cached;
            return SvgMaskStatus.Created;
        }

        if (!_nesting.TryEnter())
        {
            return SvgMaskStatus.NotRendered;
        }

        SubListId list;
        try
        {
            list = BuildContent(mask, style, bounds, region, content, viewportWidth, viewportHeight, userToViewport, depth, builder);
        }
        finally
        {
            _nesting.Leave();
        }

        bool alpha = style.GetValue(CssProperty.MaskType) == "alpha";
        softMask = alpha
            ? SoftMask.CreateAlpha(list)
            : SoftMask.CreateLuminosity(
                list,
                s_blackBackdrop,
                style.GetValue(CssProperty.ColorInterpolation) == "linearrgb" ? s_linearTable : default);
        if (shareable)
        {
            _cache[key] = softMask;
        }

        return SvgMaskStatus.Created;
    }

    private SubListId BuildContent(
        SvgElement mask,
        SvgStyle style,
        Func<RectangleF?> bounds,
        RectangleF region,
        Matrix3x2 content,
        double viewportWidth,
        double viewportHeight,
        Matrix3x2 userToViewport,
        int depth,
        DisplayListBuilder builder)
    {
        DisplayListBuilder sub = builder.BeginSubList();

        // A mask property on the mask element masks its content (CSS Masking 1); a mask that hides everything leaves the content out.
        bool hidden = false;
        bool nestedLayer = false;
        SvgMaskStatus nested = TryCreate(style, bounds, viewportWidth, viewportHeight, userToViewport, depth, sub, out SoftMask? nestedMask);
        if (nested == SvgMaskStatus.NotRendered)
        {
            hidden = true;
        }
        else if (nested == SvgMaskStatus.Created)
        {
            sub.PushLayer(new LayerParams(1f, BlendMode.Normal, isolated: true, mask: nestedMask));
            nestedLayer = true;
        }

        if (!hidden)
        {
            sub.PushClip(sub.AddPath(CreateRectangle(region)));
            bool transformed = !content.IsIdentity;
            if (transformed)
            {
                sub.PushTransform(content);
            }

            _renderer.RenderChildren(sub, mask, style, viewportWidth, viewportHeight, content * userToViewport, depth + 1);
            if (transformed)
            {
                sub.PopTransform();
            }

            sub.PopClip();
        }

        if (nestedLayer)
        {
            sub.PopLayer();
        }

        return sub.EndSubList();
    }

    private void ReportIgnored(string key)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            _reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: key);
        }
    }

    private void ReportCycle(string key)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.SvgReferenceCycle))
        {
            _reporter.Report(DiagnosticDescriptors.SvgReferenceCycle, s_location, deduplicationKey: "mask " + key);
        }
    }

    private readonly record struct MaskKey(SvgElement Mask, RectangleF Region, RectangleF Box, double ViewportWidth, double ViewportHeight, Matrix3x2 UserToViewport);
}
