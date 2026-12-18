// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// Writes the attribute groups of the two DrawingML complex types that every fill, picture and transform element shares: <c>CT_RelativeRect</c> (<c>a:srcRect</c>,
/// <c>a:fillRect</c>, <c>a:fillToRect</c>, <c>a:tileRect</c>) and <c>CT_Ratio</c> (<c>a:sx</c>, <c>a:sy</c> and the elements of the same type), the inverse of
/// <see cref="PptxValueReader.TryReadRelativeRect"/> and of the reader of <c>CT_Ratio</c> (spec 04 section 3.4, SR-CORE-043, SR-CORE-044, FR-CORE-287).
/// </summary>
/// <remarks>
/// <para>
/// <b><c>CT_RelativeRect</c>.</b> The attributes <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c> are written in this order, each as <c>ST_Percentage</c> in the form of the conformance class
/// of the writer (an integer in Transitional and in the first edition of ECMA-376, a percent string in Strict). An attribute that is 0, the schema default, is left out, so that a
/// rectangle without offsets is the element without attributes, <c>&lt;a:srcRect/&gt;</c> (SR-CORE-043). The reader gives 0 for a missing attribute, so what is written reads back
/// as the same <see cref="RelativeRect"/>.
/// </para>
/// <para>
/// <b><c>CT_Ratio</c>.</b> <c>n</c> and <c>d</c> are both required and are written exactly as the <see cref="Rational"/> holds them: a fraction that is not in lowest terms (100 over
/// 100), a negative denominator and a zero denominator are not changed (SR-CORE-044). The reader reports a zero denominator when it reads it (PS0430); the writer does not judge
/// the value.
/// </para>
/// <para>
/// The helpers write the attributes into the element that the <see cref="PptxXmlWriter"/> has just started, so that a caller that owns more attributes on the same element
/// (<c>a:srcRect</c> has none besides these) can add them; the <c>Write</c> methods that take an element name write the whole element.
/// </para>
/// </remarks>
internal static class RelativeRectWriter
{
    private static readonly PptxAttributeOrder s_rectOrder = new("l", "t", "r", "b");
    private static readonly PptxAttributeOrder s_ratioOrder = new("n", "d");

    /// <summary>
    /// Writes the element of a <c>CT_RelativeRect</c> with the attributes that are not 0.
    /// </summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="localName">The local name of the element, for example <c>srcRect</c>.</param>
    /// <param name="rect">The rectangle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="prefix"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public static void WriteElement(PptxXmlWriter writer, string prefix, string localName, RelativeRect rect)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(localName);

        writer.StartElement(prefix, localName, s_rectOrder);
        WriteAttributes(writer, rect);
        writer.EndElement();
    }

    /// <summary>
    /// Writes the attributes <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c> of a <c>CT_RelativeRect</c> that are not 0, in schema order, into the element that was started last
    /// (SR-CORE-043).
    /// </summary>
    /// <param name="writer">The part writer, with the start tag of the element open and no attribute of it written.</param>
    /// <param name="rect">The rectangle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The start tag of the element is closed.</exception>
    public static void WriteAttributes(PptxXmlWriter writer, RelativeRect rect)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WritePercentage("l", rect.Left, PercentageType.Percentage, Ratio.Zero);
        writer.WritePercentage("t", rect.Top, PercentageType.Percentage, Ratio.Zero);
        writer.WritePercentage("r", rect.Right, PercentageType.Percentage, Ratio.Zero);
        writer.WritePercentage("b", rect.Bottom, PercentageType.Percentage, Ratio.Zero);
    }

    /// <summary>
    /// Writes the element of a <c>CT_Ratio</c> with <c>n</c> and <c>d</c> as the <see cref="Rational"/> holds them (SR-CORE-044).
    /// </summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="localName">The local name of the element, for example <c>sx</c>.</param>
    /// <param name="ratio">The fraction.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="prefix"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public static void WriteRatioElement(PptxXmlWriter writer, string prefix, string localName, Rational ratio)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(localName);

        writer.StartElement(prefix, localName, s_ratioOrder);
        WriteRatioAttributes(writer, ratio);
        writer.EndElement();
    }

    /// <summary>
    /// Writes the attributes <c>n</c> and <c>d</c> of a <c>CT_Ratio</c> into the element that was started last, both always, as stored (SR-CORE-044).
    /// </summary>
    /// <param name="writer">The part writer, with the start tag of the element open and no attribute of it written.</param>
    /// <param name="ratio">The fraction.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The start tag of the element is closed.</exception>
    public static void WriteRatioAttributes(PptxXmlWriter writer, Rational ratio)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteInt64("n", ratio.Numerator);
        writer.WriteInt64("d", ratio.Denominator);
    }
}
