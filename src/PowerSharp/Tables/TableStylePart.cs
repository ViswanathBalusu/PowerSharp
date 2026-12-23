// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

/// <summary>Whether a table style turns bold or italic on (<c>ST_OnOffStyleType</c>).</summary>
public enum OnOffStyle
{
    /// <summary>The style leaves the value to the lower levels (<c>def</c>).</summary>
    Default = 0,

    /// <summary><c>on</c>.</summary>
    On = 1,

    /// <summary><c>off</c>.</summary>
    Off = 2,
}

/// <summary>The font collection of the theme that <c>a:fontRef</c> names.</summary>
public enum TableFontIndex
{
    /// <summary>The heading fonts (<c>major</c>).</summary>
    Major = 0,

    /// <summary>The body fonts (<c>minor</c>).</summary>
    Minor = 1,

    /// <summary>No collection (<c>none</c>).</summary>
    None = 2,
}

/// <summary>A fill of a table style: a fill of its own, or a reference to the fill styles of the theme.</summary>
/// <remarks>The <c>a:fill</c> or <c>a:fillRef</c> of a table style (ECMA-376 Part 1).</remarks>
[ModelHierarchy]
public abstract record StyledFill
{
    private protected StyledFill()
    {
    }
}

/// <summary>A fill written in the style.</summary>
/// <param name="Fill">The fill.</param>
/// <remarks>The <c>a:fill</c> of a table style (ECMA-376 Part 1).</remarks>
public sealed record DirectStyledFill(Fill Fill) : StyledFill;

/// <summary><c>a:fillRef</c>.</summary>
/// <param name="Index">The index into the fill styles of the theme.</param>
/// <param name="Color">The color that stands for <c>phClr</c>, or <see langword="null"/>.</param>
public sealed record ReferencedStyledFill(int Index, ColorSpec? Color = null) : StyledFill;

/// <summary>A line of a table style: a line of its own, or a reference to the line styles of the theme.</summary>
/// <remarks>The <c>a:ln</c> or <c>a:lnRef</c> of a border of a table style (ECMA-376 Part 1).</remarks>
[ModelHierarchy]
public abstract record StyledLine
{
    private protected StyledLine()
    {
    }
}

/// <summary><c>a:ln</c>.</summary>
/// <param name="Line">The line.</param>
public sealed record DirectStyledLine(LineProperties Line) : StyledLine;

/// <summary><c>a:lnRef</c>.</summary>
/// <param name="Index">The index into the line styles of the theme.</param>
/// <param name="Color">The color that stands for <c>phClr</c>, or <see langword="null"/>.</param>
public sealed record ReferencedStyledLine(int Index, ColorSpec? Color = null) : StyledLine;

/// <summary>The effects of a table background: effects of its own, or a reference to the effect styles of the theme.</summary>
/// <remarks>The <c>a:effect</c> or <c>a:effectRef</c> of a table style (ECMA-376 Part 1).</remarks>
[ModelHierarchy]
public abstract record StyledEffect
{
    private protected StyledEffect()
    {
    }
}

/// <summary><c>a:effect</c> with an effect list.</summary>
/// <param name="Effects">The effects.</param>
public sealed record DirectStyledEffect(EffectList Effects) : StyledEffect;

/// <summary><c>a:effectRef</c>.</summary>
/// <param name="Index">The index into the effect styles of the theme.</param>
/// <param name="Color">The color that stands for <c>phClr</c>, or <see langword="null"/>.</param>
public sealed record ReferencedStyledEffect(int Index, ColorSpec? Color = null) : StyledEffect;

/// <summary>The font of the text of a table style: typefaces, or a reference to the theme.</summary>
/// <remarks>The font of <c>a:tcTxStyle</c> (ECMA-376 Part 1).</remarks>
[ModelHierarchy]
public abstract record TableFontStyle
{
    private protected TableFontStyle()
    {
    }
}

/// <summary><c>a:font</c>.</summary>
/// <param name="Latin">The Latin font.</param>
/// <param name="EastAsian">The East Asian font.</param>
/// <param name="ComplexScript">The complex-script font.</param>
public sealed record TypefaceTableFontStyle(TextFont? Latin, TextFont? EastAsian, TextFont? ComplexScript) : TableFontStyle;

/// <summary><c>a:fontRef</c>.</summary>
/// <param name="Index">The font collection.</param>
/// <param name="Color">The color of the reference, or <see langword="null"/>.</param>
public sealed record ReferencedTableFontStyle(TableFontIndex Index, ColorSpec? Color = null) : TableFontStyle;

/// <summary>What a table style says about the text of its cells (<c>a:tcTxStyle</c>).</summary>
/// <param name="Bold">Bold, or <see langword="null"/> when not declared.</param>
/// <param name="Italic">Italic, or <see langword="null"/> when not declared.</param>
/// <param name="Font">The font, or <see langword="null"/>.</param>
/// <param name="Color">The text color, or <see langword="null"/>.</param>
public sealed record TableCellTextStyle(OnOffStyle? Bold, OnOffStyle? Italic, TableFontStyle? Font, ColorSpec? Color);

/// <summary>What a table style says about its cells (<c>a:tcStyle</c>).</summary>
/// <param name="Borders">The borders.</param>
/// <param name="Fill">The fill.</param>
/// <param name="Cell3D">The 3D format.</param>
public sealed record TableCellStyle(TableBorderStyle? Borders, StyledFill? Fill, Cell3D? Cell3D);

/// <summary>The borders of a region of a table style (<c>a:tcBdr</c>).</summary>
/// <param name="Left"><c>a:left</c>.</param>
/// <param name="Right"><c>a:right</c>.</param>
/// <param name="Top"><c>a:top</c>.</param>
/// <param name="Bottom"><c>a:bottom</c>.</param>
/// <param name="InsideHorizontal"><c>a:insideH</c>.</param>
/// <param name="InsideVertical"><c>a:insideV</c>.</param>
/// <param name="DiagonalDown"><c>a:tl2br</c>.</param>
/// <param name="DiagonalUp"><c>a:tr2bl</c>.</param>
public sealed record TableBorderStyle(
    StyledLine? Left,
    StyledLine? Right,
    StyledLine? Top,
    StyledLine? Bottom,
    StyledLine? InsideHorizontal,
    StyledLine? InsideVertical,
    StyledLine? DiagonalDown,
    StyledLine? DiagonalUp);

/// <summary>The background of a table style (<c>a:tblBg</c>).</summary>
/// <param name="Fill">The fill.</param>
/// <param name="Effect">The effects.</param>
public sealed record TableBackgroundStyle(StyledFill? Fill, StyledEffect? Effect);

/// <summary>The formatting of one region of a table style.</summary>
/// <param name="Text">The text formatting (<c>a:tcTxStyle</c>).</param>
/// <param name="Cell">The cell formatting (<c>a:tcStyle</c>).</param>
public sealed record TableStylePart(TableCellTextStyle? Text, TableCellStyle? Cell);
