// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Xml;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// Writes a <see cref="StrokeStyle"/> as the stroke attributes of an XPS <c>Path</c> (spec 28 FR-XPS-024 to FR-XPS-028, SR-XPS-013, SR-XPS-020; ECMA-388, the
/// <c>Path</c> element).
/// </summary>
/// <remarks>
/// <para>
/// <b>Attributes.</b> A stroke carries every attribute that FR-XPS-024 names, the defaults of XPS included, so that a consumer never depends on a default:
/// <c>StrokeThickness</c>, <c>StrokeLineJoin</c>, <c>StrokeMiterLimit</c>, <c>StrokeStartLineCap</c>, <c>StrokeEndLineCap</c> and, for a dashed style, <c>StrokeDashArray</c>,
/// <c>StrokeDashOffset</c> and <c>StrokeDashCap</c>. The Stroke brush is written by the caller (<see cref="XpsPathWriter"/>) before them. The order is that of the
/// <c>Path</c> element of ECMA-388, <c>Stroke</c>, <c>StrokeDashArray</c>, <c>StrokeDashCap</c>, <c>StrokeDashOffset</c>, <c>StrokeEndLineCap</c>, <c>StrokeStartLineCap</c>,
/// <c>StrokeLineJoin</c>, <c>StrokeMiterLimit</c>, <c>StrokeThickness</c>; it has no meaning for a consumer, and it keeps the bytes deterministic.
/// </para>
/// <para>
/// <b>Units.</b> The markup of a page is in points (the root canvas scales it, FR-XPS-020), so the thickness is the width of the style in points. Numbers are written by
/// <see cref="XpsNumberFormat.Coordinate(double)"/>, rounded to 1/10,000; a positive width that rounds to zero is written as <see cref="MinimumThickness"/>, because a zero
/// thickness is not a visible stroke (FR-XPS-027 gives the hairline its own width).
/// </para>
/// <para>
/// <b>Dashes (FR-XPS-025).</b> XPS measures the dash array and the dash offset in multiples of <c>StrokeThickness</c>, so both are divided by the thickness that is
/// <em>written</em> (the width rounded to 1/10,000), which makes the dash lengths a consumer derives equal to those of the style whatever the rounding of the width. A
/// dash or gap that rounds to zero is written as <see cref="MinimumThickness"/>, since a zero-length dash has no defined meaning for a consumer. The offset is divided as
/// it is: it may be negative or longer than the pattern, and the display list takes it modulo the pattern too.
/// </para>
/// <para>
/// <b>Dash caps (FR-XPS-026).</b> XPS caps every dash with <c>StrokeDashCap</c> and the ends of the path with the start and end caps. <see cref="StrokeStyle.CapsOnDashes"/>
/// <see langword="true"/> gives the dashes the cap of the style; <see langword="false"/> gives them <c>Flat</c>, so only the path ends are capped. Flat, Square and Round map
/// to <c>Flat</c>, <c>Square</c> and <c>Round</c>. XPS has no cap that the display list lacks (its <c>Triangle</c> is never written).
/// </para>
/// <para>
/// <b>Hairlines (FR-XPS-027).</b> A width of 0 is one device pixel in the display list. XPS has no such stroke, so it is written with the thickness
/// <see cref="HairlineThickness"/>, 0.75 pt (one pixel at 96 dpi), and a dashed hairline divides its dashes by that width. This is a fixed width, not a device-pixel one: it
/// scales with the page. The XPS meaning of <c>StrokeThickness="0"</c> is not relied on (spec 28 open question 5).
/// </para>
/// <para>
/// <b>Miter limit (FR-XPS-028).</b> The limit of the style is written, clamped to at least 1; a style cannot hold less, so the clamp only guards values that bypassed the
/// style.
/// </para>
/// </remarks>
internal static class XpsStrokeWriter
{
    /// <summary>The thickness of a hairline stroke, in points: one pixel at 96 dpi (FR-XPS-027).</summary>
    public const double HairlineThickness = 0.75;

    /// <summary>The smallest positive number that the markup can hold: 1/10,000 (the rounding of a coordinate).</summary>
    public const double MinimumThickness = 0.0001;

    /// <summary>The value of <c>StrokeDashCap</c> that stops the dashes from getting the cap of the line (FR-XPS-026).</summary>
    public const string FlatCap = "Flat";

    private const double MinimumMiterLimit = 1d;

    /// <summary>Gets the thickness that a style is written with, in points: its width, or <see cref="HairlineThickness"/> for a hairline (FR-XPS-027).</summary>
    /// <param name="style">The stroke style.</param>
    /// <returns>The thickness as it is written: rounded to 1/10,000, and at least <see cref="MinimumThickness"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static decimal Thickness(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (style.IsHairline)
        {
            return (decimal)HairlineThickness;
        }

        double value = style.Width;
        if (value > XpsNumberFormat.MaxMagnitude)
        {
            throw new ArgumentException("A stroke width is at most 1e9 points; the value was " + value.ToString("R", CultureInfo.InvariantCulture) + ".", nameof(style));
        }

        decimal width = Math.Round((decimal)value, XpsNumberFormat.CoordinateDecimals, MidpointRounding.AwayFromZero);
        return width < (decimal)MinimumThickness ? (decimal)MinimumThickness : width;
    }

    /// <summary>Gets the miter limit that a style is written with (FR-XPS-028).</summary>
    /// <param name="style">The stroke style.</param>
    /// <returns>The limit of the style, and at least 1.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static double MiterLimit(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        double limit = style.MiterLimit;
        return double.IsNaN(limit) || limit < MinimumMiterLimit ? MinimumMiterLimit : limit;
    }

    /// <summary>Formats the dash array of a style in multiples of the thickness (FR-XPS-025).</summary>
    /// <param name="style">The stroke style.</param>
    /// <returns>The lengths separated by one space, for example <c>3 1</c> for the dashes 6 and 2 of a stroke 2 wide; the empty string for a solid style.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static string DashArray(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        ReadOnlySpan<float> dashes = style.DashArray;
        if (dashes.IsEmpty)
        {
            return string.Empty;
        }

        double thickness = (double)Thickness(style);
        string[] parts = new string[dashes.Length];
        for (int i = 0; i < dashes.Length; i++)
        {
            string text = XpsNumberFormat.Coordinate((double)dashes[i] / thickness);
            parts[i] = text == "0" ? XpsNumberFormat.Coordinate(MinimumThickness) : text;
        }

        return string.Join(' ', parts);
    }

    /// <summary>Formats the dash offset of a style in multiples of the thickness (FR-XPS-025).</summary>
    /// <param name="style">The stroke style.</param>
    /// <returns>The offset divided by the thickness, for example <c>1.5</c> for the offset 3 of a stroke 2 wide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static string DashOffset(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return XpsNumberFormat.Coordinate((double)style.DashOffset / (double)Thickness(style));
    }

    /// <summary>Gets the value of <c>StrokeStartLineCap</c> and <c>StrokeEndLineCap</c> for a cap (SR-XPS-020).</summary>
    /// <param name="cap">The cap.</param>
    /// <returns><c>Flat</c>, <c>Round</c> or <c>Square</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cap"/> is not defined.</exception>
    public static string CapValue(StrokeCap cap)
    {
        return cap switch
        {
            StrokeCap.Flat => "Flat",
            StrokeCap.Round => "Round",
            StrokeCap.Square => "Square",
            _ => throw new ArgumentOutOfRangeException(nameof(cap), cap, "The cap is not defined."),
        };
    }

    /// <summary>Gets the value of <c>StrokeLineJoin</c> for a join (SR-XPS-020).</summary>
    /// <param name="join">The join.</param>
    /// <returns><c>Miter</c>, <c>Round</c> or <c>Bevel</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="join"/> is not defined.</exception>
    public static string JoinValue(StrokeJoin join)
    {
        return join switch
        {
            StrokeJoin.Miter => "Miter",
            StrokeJoin.Round => "Round",
            StrokeJoin.Bevel => "Bevel",
            _ => throw new ArgumentOutOfRangeException(nameof(join), join, "The join is not defined."),
        };
    }

    /// <summary>Gets the value of <c>StrokeDashCap</c> of a style (FR-XPS-026).</summary>
    /// <param name="style">The stroke style.</param>
    /// <returns>The cap of the style when <see cref="StrokeStyle.CapsOnDashes"/> is <see langword="true"/>, otherwise <see cref="FlatCap"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static string DashCapValue(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.CapsOnDashes ? CapValue(style.Cap) : FlatCap;
    }

    /// <summary>
    /// Writes the stroke attributes of a style on the open <c>Path</c> start tag, after the <c>Stroke</c> brush, in the order of the class remarks (FR-XPS-024,
    /// FR-XPS-025, FR-XPS-026, FR-XPS-027, FR-XPS-028, SR-XPS-020).
    /// </summary>
    /// <param name="xml">The writer; the start tag of a <c>Path</c> is open and its attributes up to <c>Stroke</c> have been written.</param>
    /// <param name="style">The stroke style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public static void WriteAttributes(XmlWriter xml, StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(xml);
        WriteAttributes(xml, Resolve(style));
    }

    /// <summary>Formats every attribute value of a style, so that a value that cannot be written fails before an element is started.</summary>
    /// <param name="style">The stroke style.</param>
    /// <returns>The attribute values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The width, the miter limit, a dash length or the offset is larger than 1e9 once expressed as the markup needs it.</exception>
    public static StrokeAttributes Resolve(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        string cap = CapValue(style.Cap);
        return new StrokeAttributes(
            style.IsDashed ? DashArray(style) : null,
            style.IsDashed ? DashCapValue(style) : null,
            style.IsDashed ? DashOffset(style) : null,
            cap,
            JoinValue(style.Join),
            XpsNumberFormat.Coordinate(MiterLimit(style)),
            XpsNumberFormat.Coordinate((double)Thickness(style)));
    }

    /// <summary>Writes resolved stroke attributes on the open <c>Path</c> start tag, after the <c>Stroke</c> brush.</summary>
    /// <param name="xml">The writer; the start tag of a <c>Path</c> is open.</param>
    /// <param name="attributes">The values from <see cref="Resolve(StrokeStyle)"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    public static void WriteAttributes(XmlWriter xml, StrokeAttributes attributes)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (attributes.DashArray is not null)
        {
            xml.WriteAttributeString("StrokeDashArray", attributes.DashArray);
            xml.WriteAttributeString("StrokeDashCap", attributes.DashCap);
            xml.WriteAttributeString("StrokeDashOffset", attributes.DashOffset);
        }

        xml.WriteAttributeString("StrokeEndLineCap", attributes.Cap);
        xml.WriteAttributeString("StrokeStartLineCap", attributes.Cap);
        xml.WriteAttributeString("StrokeLineJoin", attributes.Join);
        xml.WriteAttributeString("StrokeMiterLimit", attributes.MiterLimit);
        xml.WriteAttributeString("StrokeThickness", attributes.Thickness);
    }

    /// <summary>The attribute values of a stroke as they are written; the three dash values are <see langword="null"/> for a solid style.</summary>
    /// <param name="DashArray">The value of <c>StrokeDashArray</c>.</param>
    /// <param name="DashCap">The value of <c>StrokeDashCap</c>.</param>
    /// <param name="DashOffset">The value of <c>StrokeDashOffset</c>.</param>
    /// <param name="Cap">The value of <c>StrokeStartLineCap</c> and <c>StrokeEndLineCap</c>.</param>
    /// <param name="Join">The value of <c>StrokeLineJoin</c>.</param>
    /// <param name="MiterLimit">The value of <c>StrokeMiterLimit</c>.</param>
    /// <param name="Thickness">The value of <c>StrokeThickness</c>.</param>
    internal readonly record struct StrokeAttributes(string? DashArray, string? DashCap, string? DashOffset, string Cap, string Join, string MiterLimit, string Thickness);
}
