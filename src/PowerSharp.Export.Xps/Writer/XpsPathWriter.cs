// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// Writes the <c>Path</c> element of a filled or stroked display-list path with a solid paint (spec 28 FR-XPS-024, FR-XPS-040, SR-XPS-013).
/// </summary>
/// <remarks>
/// <para>
/// <b>Fill.</b> <c>&lt;Path Data="F1 …" Fill="#RRGGBB"/&gt;</c>: the geometry with the fill rule of the command (FR-XPS-022) and the color as an attribute. A fill whose path is empty,
/// or whose color is fully transparent once it is quantized to 8 bits, draws nothing and writes nothing (<see cref="IsVisible"/>).
/// </para>
/// <para>
/// <b>Stroke.</b> <c>&lt;Path Data="F1 …" Stroke="#RRGGBB" StrokeThickness="…" …/&gt;</c> with the attributes of <see cref="XpsStrokeWriter"/>. The geometry carries the non-zero rule,
/// which a stroke does not use; the display list has no rule for strokes. There is no <c>Fill</c> attribute, so the area is not filled.
/// </para>
/// <para>
/// <b>Color (FR-XPS-040).</b> <c>#AARRGGBB</c> in upper case, the alpha left out as <c>#RRGGBB</c> when it is 255; the components are the 8-bit values of
/// <see cref="ColorFExtensions.ToRgba8"/>, as every backend quantizes them. Constant opacity is the alpha of the color (FR-XPS-050: one brush).
/// </para>
/// <para>
/// <b>Not here.</b> Gradient, pattern and image paints are brushes of other stories (S28.04); their writers call these methods for the solid paints only. The page background
/// is a fill of the page rectangle (<see cref="WriteRectangle"/>).
/// </para>
/// </remarks>
internal static class XpsPathWriter
{
    private const string PathElement = "Path";

    private const string Digits = "0123456789ABCDEF";

    /// <summary>Formats a color as the value of a <c>Fill</c> or <c>Stroke</c> attribute (FR-XPS-040).</summary>
    /// <param name="color">The straight color.</param>
    /// <returns><c>#RRGGBB</c> when the 8-bit alpha is 255, otherwise <c>#AARRGGBB</c>, with upper-case hexadecimal digits.</returns>
    public static string FormatColor(ColorF color)
    {
        Rgba32 value = color.ToRgba8();
        bool opaque = value.A == byte.MaxValue;
        return string.Create(opaque ? 7 : 9, value, static (span, c) =>
        {
            int index = 0;
            span[index++] = '#';
            if (span.Length == 9)
            {
                span[index++] = Digits[c.A >> 4];
                span[index++] = Digits[c.A & 0xF];
            }

            span[index++] = Digits[c.R >> 4];
            span[index++] = Digits[c.R & 0xF];
            span[index++] = Digits[c.G >> 4];
            span[index++] = Digits[c.G & 0xF];
            span[index++] = Digits[c.B >> 4];
            span[index] = Digits[c.B & 0xF];
        });
    }

    /// <summary>Tells whether painting with a color changes the page.</summary>
    /// <param name="color">The color.</param>
    /// <returns><see langword="false"/> when the 8-bit alpha is 0, so that nothing is drawn.</returns>
    public static bool IsVisible(ColorF color)
    {
        return color.ToRgba8().A != 0;
    }

    /// <summary>Writes the <c>Path</c> of a filled path with a solid color; nothing for an empty path or an invisible color (FR-XPS-024, SR-XPS-013).</summary>
    /// <param name="page">The page writer; the canvases that the content lies in are open.</param>
    /// <param name="path">The path, in the points of the canvas.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <param name="color">The color of the fill.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A coordinate is larger than 1e9 in magnitude.</exception>
    public static bool WriteFill(FixedPageWriter page, Path path, FillRule fillRule, ColorF color)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(path);
        if (path.IsEmpty || !IsVisible(color))
        {
            return false;
        }

        string data = XpsGeometryWriter.Write(path, fillRule);
        page.Xml.WriteStartElement(PathElement, page.Namespace);
        page.Xml.WriteAttributeString("Data", data);
        page.Xml.WriteAttributeString("Fill", FormatColor(color));
        page.Xml.WriteEndElement();
        return true;
    }

    /// <summary>Writes the <c>Path</c> of a stroked path with a solid color; nothing for an empty path or an invisible color (FR-XPS-024 to FR-XPS-028, SR-XPS-013, SR-XPS-020).</summary>
    /// <param name="page">The page writer; the canvases that the content lies in are open.</param>
    /// <param name="path">The path, in the points of the canvas.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="color">The color of the stroke.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A coordinate, a width or a dash length is larger than 1e9 in magnitude.</exception>
    public static bool WriteStroke(FixedPageWriter page, Path path, StrokeStyle style, ColorF color)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        if (path.IsEmpty || !IsVisible(color))
        {
            return false;
        }

        // Everything that can fail is formatted before the element starts, so that a failure leaves the page as it was.
        string data = XpsGeometryWriter.Write(path, FillRule.NonZero);
        string stroke = FormatColor(color);
        XpsStrokeWriter.StrokeAttributes attributes = XpsStrokeWriter.Resolve(style);
        page.Xml.WriteStartElement(PathElement, page.Namespace);
        page.Xml.WriteAttributeString("Data", data);
        page.Xml.WriteAttributeString("Stroke", stroke);
        XpsStrokeWriter.WriteAttributes(page.Xml, attributes);
        page.Xml.WriteEndElement();
        return true;
    }

    /// <summary>Writes the <c>Path</c> of a filled rectangle with a solid color, for the background of a page; nothing for an invisible color.</summary>
    /// <param name="page">The page writer; the root canvas is open.</param>
    /// <param name="width">The width of the rectangle in points, finite and above zero.</param>
    /// <param name="height">The height of the rectangle in points, finite and above zero.</param>
    /// <param name="color">The color of the fill.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A size is larger than 1e9.</exception>
    public static bool WriteRectangle(FixedPageWriter page, float width, float height, ColorF color)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!IsVisible(color))
        {
            return false;
        }

        string w = XpsNumberFormat.Coordinate(width);
        string h = XpsNumberFormat.Coordinate(height);
        page.Xml.WriteStartElement(PathElement, page.Namespace);
        page.Xml.WriteAttributeString("Data", XpsGeometryWriter.NonZeroPrefix + " M 0,0 L " + w + ",0 L " + w + "," + h + " L 0," + h + " Z");
        page.Xml.WriteAttributeString("Fill", FormatColor(color));
        page.Xml.WriteEndElement();
        return true;
    }
}
