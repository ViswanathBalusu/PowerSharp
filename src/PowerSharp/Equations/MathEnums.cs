// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;

namespace PowerSharp.Equations;

// The enumerations of the OMML simple types (ECMA-376 part 1 section 22.1.2, spec 19 section 3.3, FR-MTH-003, IR-MTH-001). Every
// enumeration lists its schema members in the order of the tokens of MathTokens and ends with Unknown, which has no token of its
// own: a reader maps a token that the schema does not define to Unknown and the property that holds the value keeps the raw token
// (spec 19 section 3.3, SR-MTH-011). The properties that hold these values are nullable in the model; null means that the
// attribute is absent and the default of spec 19 section 6.1 or section 5.2 applies.

/// <summary>
/// How a math paragraph is placed in the width available to it (<c>m:oMathParaPr/m:jc@m:val</c>, <c>ST_Jc</c> of ECMA-376 part 1
/// section 22.1.2.57, spec 19 FR-MTH-189, SR-MTH-002). The default is <see cref="CenterGroup"/>.
/// </summary>
public enum MathJustification
{
    /// <summary>The paragraph is aligned at the left (<c>left</c>).</summary>
    Left = 0,

    /// <summary>The paragraph is aligned at the right (<c>right</c>).</summary>
    Right = 1,

    /// <summary>Each zone of the paragraph is centered on its own (<c>center</c>).</summary>
    Center = 2,

    /// <summary>The zones are aligned at their left edges and the group is centered (<c>centerGroup</c>); the default.</summary>
    CenterGroup = 3,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 4,
}

/// <summary>
/// The form of a fraction (<c>m:fPr/m:type@m:val</c>, <c>ST_FType</c> of ECMA-376 part 1 section 22.1.2.40, spec 19 SR-MTH-026).
/// The default is <see cref="Bar"/>.
/// </summary>
public enum MathFractionKind
{
    /// <summary>The numerator is stacked over the denominator with a fraction bar (<c>bar</c>); the default.</summary>
    Bar = 0,

    /// <summary>The numerator and the denominator are set diagonally, separated by a slash (<c>skw</c>).</summary>
    Skewed = 1,

    /// <summary>The fraction is set on one line, separated by a slash (<c>lin</c>).</summary>
    Linear = 2,

    /// <summary>The numerator is stacked over the denominator without a bar (<c>noBar</c>), as in a binomial coefficient.</summary>
    NoBar = 3,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 4,
}

/// <summary>
/// The height that the delimiters of a <c>m:d</c> structure take (<c>m:dPr/m:shp@m:val</c>, <c>ST_Shp</c> of ECMA-376 part 1 section
/// 22.1.2.109, spec 19 SR-MTH-024). The default is <see cref="Centered"/>.
/// </summary>
public enum MathDelimiterShape
{
    /// <summary>The delimiters are centered on the content and as tall as the content needs (<c>centered</c>); the default.</summary>
    Centered = 0,

    /// <summary>The delimiters are as tall as the tallest argument, so that they match each other (<c>match</c>).</summary>
    Match = 1,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 2,
}

/// <summary>
/// Where the limits of an n-ary operator sit (<c>m:naryPr/m:limLoc@m:val</c>, <c>ST_LimLoc</c> of ECMA-376 part 1 section 22.1.2.62,
/// spec 19 FR-MTH-031, SR-MTH-032). When the attribute is absent the location depends on the operator (spec 19 section 6.1).
/// </summary>
public enum MathLimitLocation
{
    /// <summary>The limits are under and over the operator (<c>undOvr</c>).</summary>
    UnderOver = 0,

    /// <summary>The limits are a subscript and a superscript of the operator (<c>subSup</c>).</summary>
    SubSuperscript = 1,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 2,
}

/// <summary>
/// A position above or below the base (<c>m:barPr/m:pos@m:val</c> and <c>m:groupChrPr/m:pos@m:val</c> and <c>m:vertJc@m:val</c>,
/// <c>ST_TopBot</c> of ECMA-376 part 1 section 22.1.2.114, spec 19 FR-MTH-021, FR-MTH-028).
/// </summary>
public enum MathVerticalPosition
{
    /// <summary>Above the base (<c>top</c>).</summary>
    Top = 0,

    /// <summary>Below the base (<c>bot</c>).</summary>
    Bottom = 1,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 2,
}

/// <summary>
/// The vertical alignment of a matrix or an equation array against its surroundings (<c>m:baseJc@m:val</c>, <c>ST_YAlign</c> of
/// ECMA-376 part 1 section 22.1.2.118, spec 19 FR-MTH-025, FR-MTH-030, SR-MTH-025). The default is <see cref="Center"/>.
/// </summary>
public enum MathVerticalAlignment
{
    /// <summary>The top row is aligned with the baseline of the surroundings (<c>top</c>).</summary>
    Top = 0,

    /// <summary>The center of the object is aligned with the baseline of the surroundings (<c>center</c>); the default.</summary>
    Center = 1,

    /// <summary>The bottom row is aligned with the baseline of the surroundings (<c>bot</c>).</summary>
    Bottom = 2,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 3,
}

/// <summary>
/// The horizontal alignment of the cells of a matrix column (<c>m:mcPr/m:mcJc@m:val</c>, <c>ST_XAlign</c> of ECMA-376 part 1
/// section 22.1.2.117, spec 19 FR-MTH-071, SR-MTH-030). The default is <see cref="Center"/>.
/// </summary>
public enum MathHorizontalAlignment
{
    /// <summary>The cells are aligned at the left (<c>left</c>).</summary>
    Left = 0,

    /// <summary>The cells are centered (<c>center</c>); the default.</summary>
    Center = 1,

    /// <summary>The cells are aligned at the right (<c>right</c>).</summary>
    Right = 2,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 3,
}

/// <summary>
/// How the spacing between the rows or columns of a matrix or an equation array is computed (<c>m:rSpRule@m:val</c> and
/// <c>m:cGpRule@m:val</c>, <c>ST_SpacingRule</c> of ECMA-376 part 1 section 22.1.2.105, spec 19 SR-MTH-025, SR-MTH-030). The
/// schema stores the member as the integer 0 to 4, so the tokens are the digits. One enumeration serves rows and columns.
/// </summary>
public enum MathSpacingRule
{
    /// <summary>Single spacing (token <c>0</c>); the default.</summary>
#pragma warning disable CA1720 // Single is the schema name of the rule (spec 19 section 3.3); it is not the System.Single type.
    Single = 0,
#pragma warning restore CA1720

    /// <summary>One and a half times the single spacing (token <c>1</c>).</summary>
    OneAndHalf = 1,

    /// <summary>Double spacing (token <c>2</c>).</summary>
#pragma warning disable CA1720 // Double is the schema name of the rule (spec 19 section 3.3); it is not the System.Double type.
    Double = 2,
#pragma warning restore CA1720

    /// <summary>The spacing is exactly the value of the accompanying spacing attribute, in points (token <c>3</c>).</summary>
    Exactly = 3,

    /// <summary>The spacing is the single spacing times the accompanying value, in lines (token <c>4</c>).</summary>
    Multiple = 4,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 5,
}

/// <summary>
/// The alphabet of a math run (<c>m:rPr/m:scr@m:val</c>, <c>ST_Script</c> of ECMA-376 part 1 section 22.1.2.108, spec 19
/// FR-MTH-050, SR-MTH-051). Together with <see cref="MathStyle"/> it selects the mathematical alphanumeric characters that draw
/// the run.
/// </summary>
public enum MathScript
{
    /// <summary>The Roman alphabet (<c>roman</c>).</summary>
    Roman = 0,

    /// <summary>The script alphabet (<c>script</c>).</summary>
    Script = 1,

    /// <summary>The fraktur alphabet (<c>fraktur</c>).</summary>
    Fraktur = 2,

    /// <summary>The double-struck alphabet (<c>double-struck</c>).</summary>
    DoubleStruck = 3,

    /// <summary>The sans-serif alphabet (<c>sans-serif</c>).</summary>
    SansSerif = 4,

    /// <summary>The monospace alphabet (<c>monospace</c>).</summary>
    Monospace = 5,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 6,
}

/// <summary>
/// The weight and slant of a math run (<c>m:rPr/m:sty@m:val</c>, <c>ST_Style</c> of ECMA-376 part 1 section 22.1.2.113, spec 19
/// FR-MTH-050, SR-MTH-051). When the attribute is absent the style follows spec 19 section 6.6.3.
/// </summary>
public enum MathStyle
{
    /// <summary>Upright and regular (<c>p</c>).</summary>
    Plain = 0,

    /// <summary>Bold (<c>b</c>).</summary>
    Bold = 1,

    /// <summary>Italic (<c>i</c>).</summary>
    Italic = 2,

    /// <summary>Bold and italic (<c>bi</c>).</summary>
    BoldItalic = 3,

    /// <summary>A token that the schema does not define.</summary>
    Unknown = 4,
}

/// <summary>
/// The tokens of one enumeration of this file: the schema tokens in the order of the members, and the <c>Unknown</c> member that
/// follows them and has no token of its own. Token comparison is ordinal and case-sensitive, like every XSD enumeration.
/// </summary>
/// <typeparam name="TEnum">An enumeration with the default <see cref="int"/> underlying type whose last member is <c>Unknown</c>.</typeparam>
internal sealed class MathTokenTable<TEnum>
    where TEnum : unmanaged, Enum
{
    private readonly string[] _tokens;

    /// <summary>Initializes the table.</summary>
    /// <param name="tokens">The schema tokens, indexed by the value of the member they stand for.</param>
    internal MathTokenTable(string[] tokens)
    {
        _tokens = tokens;
    }

    /// <summary>Gets the number of schema tokens, which is the value of the <c>Unknown</c> member.</summary>
    internal int Count => _tokens.Length;

    /// <summary>Gets the <c>Unknown</c> member.</summary>
    internal TEnum Unknown => FromIndex(_tokens.Length);

    /// <summary>Returns whether <paramref name="value"/> is a member that has a schema token.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for every member except <c>Unknown</c> and values that are not members.</returns>
    internal bool IsKnown(TEnum value)
    {
        return (uint)ToIndex(value) < (uint)_tokens.Length;
    }

    /// <summary>Returns whether <paramref name="value"/> is the <c>Unknown</c> member.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the value is <c>Unknown</c>.</returns>
    internal bool IsUnknown(TEnum value)
    {
        return ToIndex(value) == _tokens.Length;
    }

    /// <summary>Gets the schema token of a known member.</summary>
    /// <param name="value">A member other than <c>Unknown</c>.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <c>Unknown</c> or not a member.</exception>
    internal string ToToken(TEnum value)
    {
        int index = ToIndex(value);
        if ((uint)index >= (uint)_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value has no schema token.");
        }

        return _tokens[index];
    }

    /// <summary>Maps a token to its member; every other spelling, including a different case, is <c>Unknown</c>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The member.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal TEnum Parse(string token)
    {
        int index = ModelProperty.IndexOfToken(_tokens, token);
        return FromIndex(index < 0 ? _tokens.Length : index);
    }

    /// <summary>Maps a token to its member.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="value">The member, or <c>Unknown</c> when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal bool TryParse(string token, out TEnum value)
    {
        int index = ModelProperty.IndexOfToken(_tokens, token);
        value = FromIndex(index < 0 ? _tokens.Length : index);
        return index >= 0;
    }

    private static int ToIndex(TEnum value)
    {
        return Unsafe.As<TEnum, int>(ref value);
    }

    private static TEnum FromIndex(int index)
    {
        return Unsafe.As<int, TEnum>(ref index);
    }
}

/// <summary>The token tables of the OMML enumerations (SR-MTH-002, SR-MTH-024 to SR-MTH-026, SR-MTH-030, SR-MTH-032, SR-MTH-051).</summary>
internal static class MathTokens
{
    /// <summary>The tokens of <see cref="MathJustification"/> (<c>ST_Jc</c>).</summary>
    internal static readonly MathTokenTable<MathJustification> Justifications = new(["left", "right", "center", "centerGroup"]);

    /// <summary>The tokens of <see cref="MathFractionKind"/> (<c>ST_FType</c>).</summary>
    internal static readonly MathTokenTable<MathFractionKind> FractionKinds = new(["bar", "skw", "lin", "noBar"]);

    /// <summary>The tokens of <see cref="MathDelimiterShape"/> (<c>ST_Shp</c>).</summary>
    internal static readonly MathTokenTable<MathDelimiterShape> DelimiterShapes = new(["centered", "match"]);

    /// <summary>The tokens of <see cref="MathLimitLocation"/> (<c>ST_LimLoc</c>).</summary>
    internal static readonly MathTokenTable<MathLimitLocation> LimitLocations = new(["undOvr", "subSup"]);

    /// <summary>The tokens of <see cref="MathVerticalPosition"/> (<c>ST_TopBot</c>).</summary>
    internal static readonly MathTokenTable<MathVerticalPosition> VerticalPositions = new(["top", "bot"]);

    /// <summary>The tokens of <see cref="MathVerticalAlignment"/> (<c>ST_YAlign</c>).</summary>
    internal static readonly MathTokenTable<MathVerticalAlignment> VerticalAlignments = new(["top", "center", "bot"]);

    /// <summary>The tokens of <see cref="MathHorizontalAlignment"/> (<c>ST_XAlign</c>).</summary>
    internal static readonly MathTokenTable<MathHorizontalAlignment> HorizontalAlignments = new(["left", "center", "right"]);

    /// <summary>The tokens of <see cref="MathSpacingRule"/> (<c>ST_SpacingRule</c>, the integers 0 to 4 written as digits).</summary>
    internal static readonly MathTokenTable<MathSpacingRule> SpacingRules = new(["0", "1", "2", "3", "4"]);

    /// <summary>The tokens of <see cref="MathScript"/> (<c>ST_Script</c>).</summary>
    internal static readonly MathTokenTable<MathScript> Scripts =
        new(["roman", "script", "fraktur", "double-struck", "sans-serif", "monospace"]);

    /// <summary>The tokens of <see cref="MathStyle"/> (<c>ST_Style</c>).</summary>
    internal static readonly MathTokenTable<MathStyle> Styles = new(["p", "b", "i", "bi"]);
}
