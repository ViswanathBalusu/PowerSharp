// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>How the values of an animated attribute are written in ODF.</summary>
internal enum OdfAnimatedValueKind
{
    /// <summary>A number or an expression with <c>x</c>, <c>y</c>, <c>width</c> and <c>height</c>.</summary>
    Expression,

    /// <summary>The same text in both.</summary>
    Text,

    /// <summary>A color.</summary>
    Color,

    /// <summary><c>solid</c> or <c>none</c> for true or false.</summary>
    Switch,

    /// <summary>A percentage for a factor.</summary>
    Percentage,
}

/// <summary>A row of table 5.11.</summary>
/// <param name="Name">The <c>smil:attributeName</c>.</param>
/// <param name="Attribute">The attribute of the model.</param>
/// <param name="Kind">How its values are written.</param>
/// <param name="IsTextStyle">Whether it belongs to the text, so that the behavior overrides the style of the child elements.</param>
internal sealed record AnimatedAttributeRow(string Name, AnimatedAttribute Attribute, OdfAnimatedValueKind Kind = OdfAnimatedValueKind.Expression, bool IsTextStyle = false)
{
    /// <summary>Gets the type of the values in the model.</summary>
    public AnimateValueType ValueType => Kind switch
    {
        OdfAnimatedValueKind.Expression or OdfAnimatedValueKind.Percentage => AnimateValueType.Number,
        OdfAnimatedValueKind.Color => AnimateValueType.Color,
        _ => AnimateValueType.String,
    };
}

/// <summary>The names of animated attributes (spec 23 table 5.11, FR-ODP-294, FR-ODP-386).</summary>
internal static class AnimatedAttributeTable
{
    // The first row of a name is what it is read as, and the first row of an attribute is what it is written as. LibreOffice writes the font-* names and
    // text-underline; the char-* names are those of OpenOffice.org.
    private static readonly AnimatedAttributeRow[] s_rows =
    [
        new("x", AnimatedAttribute.PptX),
        new("y", AnimatedAttribute.PptY),
        new("width", AnimatedAttribute.PptW),
        new("height", AnimatedAttribute.PptH),
        new("rotate", AnimatedAttribute.StyleRotation),
        new("rotate", AnimatedAttribute.R),
        new("rotate", AnimatedAttribute.PptR),
        new("skewX", AnimatedAttribute.Xshear),
        new("skewY", AnimatedAttribute.Yshear),
        new("opacity", AnimatedAttribute.StyleOpacity),
        new("visibility", AnimatedAttribute.StyleVisibility, OdfAnimatedValueKind.Text),
        new("color", AnimatedAttribute.StyleColor, OdfAnimatedValueKind.Color, IsTextStyle: true),
        new("fill-color", AnimatedAttribute.FillColorShorthand, OdfAnimatedValueKind.Color),
        new("fill-color", AnimatedAttribute.FillColor, OdfAnimatedValueKind.Color),
        new("fill", AnimatedAttribute.FillType, OdfAnimatedValueKind.Text),
        new("FillOn", AnimatedAttribute.FillOn, OdfAnimatedValueKind.Text),
        new("stroke-color", AnimatedAttribute.StrokeColor, OdfAnimatedValueKind.Color),
        new("stroke", AnimatedAttribute.StrokeOn, OdfAnimatedValueKind.Switch),
        new("dim", AnimatedAttribute.PptC, OdfAnimatedValueKind.Color),
        new("font-family", AnimatedAttribute.StyleFontFamily, OdfAnimatedValueKind.Text, IsTextStyle: true),
        new("font-size", AnimatedAttribute.StyleFontSize, OdfAnimatedValueKind.Percentage, IsTextStyle: true),
        new("font-weight", AnimatedAttribute.StyleFontWeight, OdfAnimatedValueKind.Text, IsTextStyle: true),
        new("font-style", AnimatedAttribute.StyleFontStyle, OdfAnimatedValueKind.Text, IsTextStyle: true),
        new("text-underline", AnimatedAttribute.StyleTextDecorationUnderline, OdfAnimatedValueKind.Switch, IsTextStyle: true),
        new("char-color", AnimatedAttribute.StyleColor, OdfAnimatedValueKind.Color, IsTextStyle: true),
        new("char-font-name", AnimatedAttribute.StyleFontFamily, OdfAnimatedValueKind.Text, IsTextStyle: true),
        new("char-height", AnimatedAttribute.StyleFontSize, OdfAnimatedValueKind.Percentage, IsTextStyle: true),
        new("char-weight", AnimatedAttribute.StyleFontWeight, OdfAnimatedValueKind.Text, IsTextStyle: true),
        new("char-posture", AnimatedAttribute.StyleFontStyle, OdfAnimatedValueKind.Text, IsTextStyle: true),
        new("char-underline", AnimatedAttribute.StyleTextDecorationUnderline, OdfAnimatedValueKind.Switch, IsTextStyle: true),
    ];

    private static readonly FrozenDictionary<string, AnimatedAttributeRow> s_byName =
        s_rows.DistinctBy(static row => row.Name).ToFrozenDictionary(static row => row.Name, StringComparer.Ordinal);

    // PowerPoint writes fillcolor and fillColor.
    private static readonly FrozenDictionary<string, AnimatedAttributeRow> s_byAttribute =
        s_rows.DistinctBy(static row => row.Attribute).ToFrozenDictionary(static row => row.Attribute.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the rows.</summary>
    public static IReadOnlyList<AnimatedAttributeRow> Rows => s_rows;

    /// <summary>Finds the row of a name.</summary>
    /// <param name="name">The <c>smil:attributeName</c>, or <see langword="null"/>.</param>
    /// <returns>The row, or <see langword="null"/>.</returns>
    public static AnimatedAttributeRow? Find(string? name)
    {
        return name is null ? null : s_byName.GetValueOrDefault(name.Trim());
    }

    /// <summary>Finds the row that an attribute is written with.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The row, or <see langword="null"/>.</returns>
    public static AnimatedAttributeRow? Find(AnimatedAttribute attribute)
    {
        return s_byAttribute.GetValueOrDefault(attribute.Name);
    }
}
