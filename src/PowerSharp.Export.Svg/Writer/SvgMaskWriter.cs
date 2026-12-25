// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>A rectangle in the user space of some element, in the units of the document (the points of the page).</summary>
/// <param name="MinX">The left edge.</param>
/// <param name="MinY">The top edge.</param>
/// <param name="MaxX">The right edge.</param>
/// <param name="MaxY">The bottom edge.</param>
internal readonly record struct SvgRegion(double MinX, double MinY, double MaxX, double MaxY)
{
    /// <summary>Gets the width of the rectangle.</summary>
    public double Width => MaxX - MinX;

    /// <summary>Gets the height of the rectangle.</summary>
    public double Height => MaxY - MinY;

    /// <summary>Gets the smallest rectangle, with edges on the grid of <paramref name="decimals"/> fractional digits, that holds a rectangle after a matrix is applied to it.</summary>
    /// <param name="region">The rectangle.</param>
    /// <param name="matrix">The matrix, in the row-vector convention of the display list.</param>
    /// <param name="decimals">The number of fractional digits of coordinates; the edges are rounded outward to them, so that writing the rectangle never trims it.</param>
    /// <param name="result">The rectangle that holds the four transformed corners, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the result is not finite or has no area.</returns>
    public static bool TryMap(SvgRegion region, Matrix3x2 matrix, int decimals, out SvgRegion result)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            double x = (corner & 1) == 0 ? region.MinX : region.MaxX;
            double y = (corner & 2) == 0 ? region.MinY : region.MaxY;
            double tx = (x * matrix.M11) + (y * matrix.M21) + matrix.M31;
            double ty = (x * matrix.M12) + (y * matrix.M22) + matrix.M32;
            minX = Math.Min(minX, tx);
            minY = Math.Min(minY, ty);
            maxX = Math.Max(maxX, tx);
            maxY = Math.Max(maxY, ty);
        }

        double scale = DeterministicMath.Pow(10d, decimals);
        result = new SvgRegion(Math.Floor(minX * scale) / scale, Math.Floor(minY * scale) / scale, Math.Ceiling(maxX * scale) / scale, Math.Ceiling(maxY * scale) / scale);
        return double.IsFinite(result.MinX) && double.IsFinite(result.MinY) && double.IsFinite(result.MaxX) && double.IsFinite(result.MaxY)
            && result.MaxX > result.MinX && result.MaxY > result.MinY;
    }
}

/// <summary>What a soft mask comes to once its content is written (<see cref="SvgMaskWriter.Define"/>).</summary>
internal enum SvgMaskOutcome
{
    /// <summary>The mask is 0 everywhere in its region: the layer is not visible and nothing of it is written.</summary>
    Hidden,

    /// <summary>The mask is 1 everywhere in its region: the layer is as if it had no mask.</summary>
    Opaque,

    /// <summary>The mask is defined, and the layer refers to it.</summary>
    Defined,
}

/// <summary>The result of a soft mask: what it comes to and, when it is defined, the ID of the <c>&lt;mask&gt;</c>.</summary>
/// <param name="Outcome">What the mask comes to.</param>
/// <param name="Id">The ID, <c>{prefix}mk{n}</c>, when <paramref name="Outcome"/> is <see cref="SvgMaskOutcome.Defined"/>; otherwise <see langword="null"/>.</param>
internal readonly record struct SvgMaskResult(SvgMaskOutcome Outcome, string? Id);

/// <summary>
/// Writes the soft masks of layers (spec 29 FR-SVG-042, FR-SVG-043, RR-SVG-004, section 6.3): <c>&lt;mask maskUnits="userSpaceOnUse"&gt;</c> whose content is the mask sub-list, drawn by a page emitter of its own,
/// converted by a filter to the values of the display-list mask, so that every browser reads the same mask.
/// </summary>
/// <remarks>
/// <para>
/// <b>Space and region.</b> The mask is in the user space of the <c>&lt;g&gt;</c> of the layer, which is the space of the <c>PushLayer</c> and the space in which the display list draws the mask sub-list. Its
/// region (<c>x</c>, <c>y</c>, <c>width</c>, <c>height</c>) and that of its filter are the visible area of the page, or of the tile that the content is drawn in, mapped into that space and rounded outward to the coordinate
/// precision. Nothing outside it is seen, and everything inside it is covered, which matters for a luminosity mask whose backdrop is not black: the mask is not 0 outside the content.
/// </para>
/// <para>
/// <b>Alpha masks (FR-SVG-042).</b> Under <see cref="SvgProfile.Svg2"/> the mask has <c>mask-type="alpha"</c> and the content is drawn as it is. Under <see cref="SvgProfile.Svg11"/> the content is in a
/// <c>&lt;g filter&gt;</c> whose filter is <see cref="AlphaMatrix"/>, white with the alpha of the source, so that the luminance of the mask is its alpha.
/// </para>
/// <para>
/// <b>Luminosity masks (FR-SVG-043, section 6.3).</b> The content is in a <c>&lt;g filter&gt;</c> whose filter is <see cref="LuminosityMatrix"/>, gray of 0.30 R + 0.59 G + 0.11 B that keeps the alpha, inside a
/// mask with <c>color-interpolation="sRGB"</c>; the filter has <c>color-interpolation-filters="sRGB"</c>, so the matrix is applied to the values of the display list and a browser, which takes the luminance of a gray
/// as that gray under any coefficients that sum to 1, computes the value of the mask as <c>L × alpha</c>. The backdrop of the mask is composited first: a <c>&lt;rect&gt;</c> of the region, filled with the
/// backdrop color times its alpha (the way the raster backend and the PDF writer composite it), in front of which the content is drawn; it is left out when it is black and the mask has no transfer table, because
/// black under the content gives the same <c>L × alpha</c>.
/// </para>
/// <para>
/// <b>Transfer tables.</b> A table that is not the identity becomes <c>feComponentTransfer</c> with <c>type="table"</c> and the 256 values <c>table[i] / 255</c> (four fractional digits), which maps
/// <c>i / 255</c> to <c>table[i] / 255</c>, after the matrix: on the three color channels of a luminosity mask, on the alpha of an alpha mask. The value that the table maps is the one of a pixel that the backdrop
/// (luminosity) or the alpha (alpha masks) has made opaque or whose alpha is the value, so a luminosity mask with a table always has its backdrop rectangle, which makes every pixel opaque. A table that maps every
/// value to itself is the same as none and is left out, as in PDF.
/// </para>
/// <para>
/// <b>Content that draws nothing.</b> The mask is then the same value everywhere: 0 for an alpha mask (or the first entry of its table), the luminance of the backdrop for a luminosity mask (through the table).
/// <see cref="Define"/> reports <see cref="SvgMaskOutcome.Hidden"/> when it is 0, so that the layer is not written, <see cref="SvgMaskOutcome.Opaque"/> when it is 1, so that the layer is written without a mask, and
/// otherwise defines a mask of one gray <c>&lt;rect&gt;</c>.
/// </para>
/// <para>Equal masks are written once (<see cref="SvgDefinitions"/>, FR-SVG-032); a filter is a definition of its own, shared by every mask that needs it.</para>
/// </remarks>
internal static class SvgMaskWriter
{
    /// <summary>The <c>values</c> of the matrix that makes a color white and keeps its alpha (spec 29 section 6.3, alpha masks under Svg11).</summary>
    public const string AlphaMatrix = "0 0 0 0 1 0 0 0 0 1 0 0 0 0 1 0 0 0 1 0";

    /// <summary>The <c>values</c> of the matrix that makes a color the gray 0.30 R + 0.59 G + 0.11 B and keeps its alpha (spec 29 section 6.3, luminosity masks).</summary>
    public const string LuminosityMatrix = "0.30 0.59 0.11 0 0 0.30 0.59 0.11 0 0 0.30 0.59 0.11 0 0 0 0 0 1 0";

    /// <summary>The weight of red in the luminosity of a mask (spec 29 section 6.3); the three weights sum to 1.</summary>
    public const double RedWeight = 0.30;

    /// <summary>The weight of green in the luminosity of a mask.</summary>
    public const double GreenWeight = 0.59;

    /// <summary>The weight of blue in the luminosity of a mask.</summary>
    public const double BlueWeight = 0.11;

    /// <summary>The name of the attribute that makes a group reference a mask.</summary>
    public const string MaskAttribute = "mask";

    /// <summary>The number of fractional digits of the values of a transfer table; finer than the 8 bits of a mask value.</summary>
    private const int TableDecimals = 4;

    private const string SrgbKeyword = "sRGB";

    private static readonly string[] s_colorFunctions = ["feFuncR", "feFuncG", "feFuncB"];

    private static readonly string[] s_alphaFunctions = ["feFuncA"];

    /// <summary>Defines the <c>&lt;mask&gt;</c> of a layer from the content that its sub-list was drawn to (see the remarks of the class).</summary>
    /// <param name="definitions">The definitions of the document, which intern the filter and the mask.</param>
    /// <param name="profile">The profile of the document.</param>
    /// <param name="mask">The mask of the layer.</param>
    /// <param name="region">The region of the mask, in the user space of the layer.</param>
    /// <param name="content">The markup of the mask sub-list, drawn by an emitter of its own with <paramref name="region"/> as what is visible; no element is open.</param>
    /// <returns>What the mask comes to and, for a mask that is defined, its ID, to refer to as <c>url(#id)</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not defined.</exception>
    /// <exception cref="InvalidOperationException">An element of <paramref name="content"/> is still open.</exception>
    public static SvgMaskResult Define(SvgDefinitions definitions, SvgProfile profile, SoftMask mask, SvgRegion region, SvgPageBuffer content)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(content);
        RequireProfile(profile);
        if (content.Depth != 0)
        {
            throw new InvalidOperationException("Elements of the content of the mask are still open.");
        }

        byte[]? table = EffectiveTable(mask);
        if (content.OperationCount == 0)
        {
            return DefineConstant(definitions, mask, region, table, content.CoordinateDecimals);
        }

        bool luminosity = mask.Kind == SoftMaskKind.Luminosity;
        Rgba32 backdrop = luminosity ? OpaqueBackdrop(mask) : default;
        bool drawsBackdrop = luminosity && (table is not null || backdrop.R != 0 || backdrop.G != 0 || backdrop.B != 0);

        var buffer = new SvgPageBuffer(content.CoordinateDecimals);
        string? filter = DefineFilter(definitions, buffer.CoordinateDecimals, profile, luminosity, table, region);
        StartMask(buffer, region, maskTypeAlpha: !luminosity && profile == SvgProfile.Svg2);
        if (filter is not null)
        {
            _ = buffer.StartElement("g").Attribute("filter", "url(#" + filter + ")");
        }

        if (drawsBackdrop)
        {
            _ = StartRegionRect(buffer, region).Attribute(SvgPaintWriter.FillAttribute, SvgPaintWriter.FormatColor(backdrop)).EndElement();
        }

        content.AppendTo(buffer);
        if (filter is not null)
        {
            _ = buffer.EndElement();
        }

        return new SvgMaskResult(SvgMaskOutcome.Defined, definitions.GetOrAdd(SvgDefinitionKind.Mask, buffer.EndElement()));
    }

    /// <summary>Writes <c>mask="url(#id)"</c> on the open start tag of the group of a layer.</summary>
    /// <param name="buffer">The buffer; a start tag is open.</param>
    /// <param name="id">The ID of the mask.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteReference(SvgPageBuffer buffer, string id)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(id);
        _ = buffer.Attribute(MaskAttribute, "url(#" + id + ")");
    }

    /// <summary>Gets the luminosity of an 8-bit color as the mask takes it: 0.30 R + 0.59 G + 0.11 B (spec 29 section 6.3).</summary>
    /// <param name="color">The color; its alpha is ignored.</param>
    /// <returns>The luminosity in [0, 255].</returns>
    public static double Luminosity(Rgba32 color)
    {
        return (RedWeight * color.R) + (GreenWeight * color.G) + (BlueWeight * color.B);
    }

    /// <summary>Gets the opaque color that a luminosity mask composites its sub-list on: its backdrop color times its alpha over black, as the raster backend and the PDF writer do.</summary>
    /// <param name="mask">The mask.</param>
    /// <returns>The color with an alpha of 255, opaque black when the mask has no backdrop.</returns>
    public static Rgba32 OpaqueBackdrop(SoftMask mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ColorF color = mask.BackdropColor ?? new ColorF(0f, 0f, 0f, 1f);
        float alpha = Math.Clamp(color.A, 0f, 1f);
        return new ColorF(color.R * alpha, color.G * alpha, color.B * alpha, 1f).ToRgba8();
    }

    /// <summary>Gets the transfer table of a mask unless it maps every value to itself.</summary>
    /// <param name="mask">The mask.</param>
    /// <returns>The 256 entries, or <see langword="null"/> when there is none or it is the identity.</returns>
    public static byte[]? EffectiveTable(SoftMask mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        if (!mask.HasTransferTable)
        {
            return null;
        }

        ReadOnlySpan<byte> table = mask.TransferTable;
        for (int i = 0; i < table.Length; i++)
        {
            if (table[i] != i)
            {
                return table.ToArray();
            }
        }

        return null;
    }

    private static void RequireProfile(SvgProfile profile)
    {
        if (profile is not (SvgProfile.Svg11 or SvgProfile.Svg2))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "The profile is Svg11 or Svg2.");
        }
    }

    // <mask maskUnits="userSpaceOnUse" x y width height [mask-type="alpha"] color-interpolation="sRGB">
    private static void StartMask(SvgPageBuffer buffer, SvgRegion region, bool maskTypeAlpha)
    {
        _ = buffer.StartElement("mask")
            .Attribute("maskUnits", "userSpaceOnUse")
            .Attribute("x", region.MinX)
            .Attribute("y", region.MinY)
            .Attribute("width", region.Width)
            .Attribute("height", region.Height);
        if (maskTypeAlpha)
        {
            _ = buffer.Attribute("mask-type", "alpha");
        }

        _ = buffer.Attribute("color-interpolation", SrgbKeyword);
    }

    private static SvgPageBuffer StartRegionRect(SvgPageBuffer buffer, SvgRegion region)
    {
        return buffer.StartElement("rect")
            .Attribute("x", region.MinX)
            .Attribute("y", region.MinY)
            .Attribute("width", region.Width)
            .Attribute("height", region.Height);
    }

    // The filter that converts the content to the values of the mask, or null when the content is the mask as it is (an alpha mask under Svg2 without a table).
    private static string? DefineFilter(SvgDefinitions definitions, int decimals, SvgProfile profile, bool luminosity, byte[]? table, SvgRegion region)
    {
        string? matrix = luminosity ? LuminosityMatrix : profile == SvgProfile.Svg11 ? AlphaMatrix : null;
        if (matrix is null && table is null)
        {
            return null;
        }

        var filter = new SvgPageBuffer(decimals);
        _ = filter.StartElement("filter")
            .Attribute("filterUnits", "userSpaceOnUse")
            .Attribute("x", region.MinX)
            .Attribute("y", region.MinY)
            .Attribute("width", region.Width)
            .Attribute("height", region.Height)
            .Attribute("color-interpolation-filters", SrgbKeyword);
        if (matrix is not null)
        {
            _ = filter.StartElement("feColorMatrix").Attribute("type", "matrix").Attribute("values", matrix).EndElement();
        }

        if (table is not null)
        {
            string values = FormatTable(table);
            _ = filter.StartElement("feComponentTransfer");
            foreach (string function in luminosity ? s_colorFunctions : s_alphaFunctions)
            {
                _ = filter.StartElement(function).Attribute("type", "table").Attribute("tableValues", values).EndElement();
            }

            _ = filter.EndElement();
        }

        return definitions.GetOrAdd(SvgDefinitionKind.Filter, filter.EndElement());
    }

    private static string FormatTable(byte[] table)
    {
        var text = new StringBuilder(table.Length * 7);
        for (int i = 0; i < table.Length; i++)
        {
            if (i > 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(SvgNumberFormat.Format(table[i] / 255d, TableDecimals));
        }

        return text.ToString();
    }

    // A mask whose content drew nothing is one value everywhere: a gray rectangle of the region, or no mask at all when that value is 0 or 1.
    private static SvgMaskResult DefineConstant(SvgDefinitions definitions, SoftMask mask, SvgRegion region, byte[]? table, int decimals)
    {
        int value = mask.Kind == SoftMaskKind.Luminosity ? (int)Math.Round(Luminosity(OpaqueBackdrop(mask)), MidpointRounding.AwayFromZero) : 0;
        if (table is not null)
        {
            value = table[value];
        }

        if (value == 0)
        {
            return new SvgMaskResult(SvgMaskOutcome.Hidden, null);
        }

        if (value == 255)
        {
            return new SvgMaskResult(SvgMaskOutcome.Opaque, null);
        }

        // A luminance mask of one gray, whichever type the mask had: its luminance is the value.
        var constant = new SvgPageBuffer(decimals);
        StartMask(constant, region, maskTypeAlpha: false);
        _ = StartRegionRect(constant, region).Attribute(SvgPaintWriter.FillAttribute, SvgPaintWriter.FormatColor(new Rgba32((byte)value, (byte)value, (byte)value, 255))).EndElement();
        return new SvgMaskResult(SvgMaskOutcome.Defined, definitions.GetOrAdd(SvgDefinitionKind.Mask, constant.EndElement()));
    }
}
