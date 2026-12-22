// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// The places where PowerPoint lays out equations differently from MathML Core and the TeX rules that chapter 19 section 6.6 builds on. Each value was
/// measured in the PDF that PowerPoint 16.0 build 20625 writes of equations in Cambria Math at 24 pt (chapter 19 section 6.9).
/// </summary>
/// <remarks><see cref="PowerPoint"/> is what the renderer uses; <see cref="Standard"/> switches every value to the published algorithms.</remarks>
internal sealed record MathLayoutCalibration
{
    /// <summary>The padding of <see cref="ExtendsNestedFractionBars"/>, in em: 1.2 pt at 24 pt.</summary>
    public const float NestedFractionPaddingEm = 0.05f;

    /// <summary>The overhang of <see cref="ExtendsNestedFractionBars"/>, in em: 2.4 pt at 24 pt.</summary>
    public const float NestedFractionOverhangEm = 0.1f;

    /// <summary>Gets the layout of PowerPoint.</summary>
    public static MathLayoutCalibration PowerPoint { get; } = new();

    /// <summary>Gets the layout of MathML Core and TeX.</summary>
    public static MathLayoutCalibration Standard { get; } = new()
    {
        ItalicConvention = MathItalicConvention.TeX,
        DisplayFractionsKeepSize = false,
        CentersRadicalSigns = false,
        SplitsScriptGap = false,
        AlignedScriptsShareTheSuperscriptPosition = false,
        InlineLimitsStandBeside = false,
        DisplayOperatorMinRatio = 0,
        DelimiterShortfallEm = 0,
        DelimiterGlyphShortfallEm = 0,
        OneSidedDelimiterExcessEm = 0,
        SubscriptsAreCramped = true,
        DividesDelimitersLikeContent = false,
        SeparatedArgumentsAreInline = false,
        ExtendsNestedFractionBars = false,
        KernsAtScriptEdgeOnly = false,
        AppliesColumnAlignment = true,
        TableCellsKeepDisplayStyle = false,
        ArgumentSizeEnlarges = true,
        PrefersRelationBreaks = false,
        AddsLeadingToEquations = false,
        AppliesSpacingRules = true,
        AlignsAtMarkedRuns = true,
        TablesAreInner = true,
        DelimitersAreInner = true,
        NaryBodyFollowsSpacingTable = true,
        TableRowsKeepStackGap = false,
        ContinuationIndentTwips = MathDefaults.WrapIndent,
    };

    /// <summary>Gets the italic convention of letters without a style: upper-case Greek letters are italic too.</summary>
    public MathItalicConvention ItalicConvention { get; init; } = MathItalicConvention.Iso;

    /// <summary>Gets a value indicating whether the parts of a fraction in display math keep the size of the fraction at every depth.</summary>
    public bool DisplayFractionsKeepSize { get; init; } = true;

    /// <summary>Gets a value indicating whether a radical sign that is taller than its radicand needs is centered on it.</summary>
    public bool CentersRadicalSigns { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether a subscript and a superscript that are too close move apart by the same distance, the superscript at least to
    /// <c>SuperscriptBottomMaxWithSubscript</c>.
    /// </summary>
    public bool SplitsScriptGap { get; init; } = true;

    /// <summary>Gets a value indicating whether subscripts are in cramped style, in which superscripts stand lower.</summary>
    public bool SubscriptsAreCramped { get; init; }

    /// <summary>Gets a value indicating whether aligned scripts (<c>m:alnScr</c>) both start where the superscript would, instead of where the subscript would.</summary>
    public bool AlignedScriptsShareTheSuperscriptPosition { get; init; } = true;

    /// <summary>Gets a value indicating whether the limits of an n-ary operator stand beside it outside display style, whatever its limit location.</summary>
    public bool InlineLimitsStandBeside { get; init; } = true;

    /// <summary>
    /// Gets how many times the height of its text form a large operator must have in display style, besides <c>DisplayOperatorMinHeight</c>. PowerPoint
    /// refuses the integral sign of 1.25 times and takes the one of 1.99 times.
    /// </summary>
    public float DisplayOperatorMinRatio { get; init; } = 1.3f;

    /// <summary>Gets how much lower than its content an assembled delimiter or a growing operator is, in em.</summary>
    public float DelimiterShortfallEm { get; init; } = 0.1f;

    /// <summary>
    /// Gets how much lower than the height it has to cover a delimiter may be, in em, when it is a glyph of the font. Letters from 24 to 90 pt in delimiters
    /// of 24 pt put the value between 0.1525 and 0.1567.
    /// </summary>
    public float DelimiterGlyphShortfallEm { get; init; } = 0.155f;

    /// <summary>
    /// Gets the largest height, symmetric around the axis and in em, that a delimiter has to cover; higher content only has to be covered by its own height.
    /// Measured between 1.76 and 1.90.
    /// </summary>
    public float SymmetricDelimiterMaxEm { get; init; } = 1.85f;

    /// <summary>
    /// Gets how much higher than its content a delimiter without a partner must be, in em, such as the brace of cases, when the content is not just letters.
    /// </summary>
    public float OneSidedDelimiterExcessEm { get; init; } = 0.1f;

    /// <summary>
    /// Gets a value indicating whether a delimiter that is a glyph of the font only has to be as high as its content, and stands so that the axis divides
    /// it like the content. An assembled delimiter is symmetric around the axis in both layouts.
    /// </summary>
    public bool DividesDelimitersLikeContent { get; init; } = true;

    /// <summary>Gets a value indicating whether the arguments of a delimiter with separators are in text style, at full size.</summary>
    public bool SeparatedArgumentsAreInline { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether a fraction bar reaches beyond a numerator or denominator that is itself a fraction with a bar: such a part has
    /// <see cref="NestedFractionPaddingEm"/> on both sides, and the bar begins <see cref="NestedFractionOverhangEm"/> before it when it is the widest part.
    /// </summary>
    public bool ExtendsNestedFractionBars { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the math kerning of a script is read only at its edge that faces the base; the base of a
    /// superscript is read at its top. OpenType and MathML Core also read it at the
    /// edge of the base and take the smaller value.
    /// </summary>
    public bool KernsAtScriptEdgeOnly { get; init; } = true;

    /// <summary>Gets a value indicating whether the column alignment of matrices applies. PowerPoint centers every column.</summary>
    public bool AppliesColumnAlignment { get; init; }

    /// <summary>Gets a value indicating whether the cells of matrices and equation arrays keep display style instead of taking text style.</summary>
    public bool TableCellsKeepDisplayStyle { get; init; } = true;

    /// <summary>Gets a value indicating whether <c>m:argSz</c> can make an argument larger than the text of the equation.</summary>
    public bool ArgumentSizeEnlarges { get; init; }

    /// <summary>Gets a value indicating whether a line breaks before its last relation, when it has one, even if a later binary operator fits.</summary>
    public bool PrefersRelationBreaks { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether an equation has <c>MathLeading</c> above it in its line and is at least as high as a line of its font.
    /// </summary>
    public bool AddsLeadingToEquations { get; init; } = true;

    /// <summary>Gets a value indicating whether the row and column spacing rules of matrices and equation arrays apply. PowerPoint keeps single spacing.</summary>
    public bool AppliesSpacingRules { get; init; }

    /// <summary>Gets a value indicating whether runs and boxes with <c>m:aln</c> are alignment points of an equation array. PowerPoint aligns at <c>&amp;</c> only.</summary>
    public bool AlignsAtMarkedRuns { get; init; }

    /// <summary>Gets a value indicating whether matrices and equation arrays are spaced as Inner atoms. In PowerPoint they are Ord atoms.</summary>
    public bool TablesAreInner { get; init; }

    /// <summary>Gets a value indicating whether delimiters are spaced as Inner atoms. In PowerPoint they open on the left and close on the right, as in sin(x).</summary>
    public bool DelimitersAreInner { get; init; }

    /// <summary>
    /// Gets a value indicating whether the space between an n-ary operator and its body is that of the spacing table. PowerPoint leaves a thin space, but
    /// none between limits beside a display operator and a letter, and a thin space after the body of an operator or a function when a letter follows.
    /// </summary>
    public bool NaryBodyFollowsSpacingTable { get; init; }

    /// <summary>Gets a value indicating whether tall rows of a table keep the gap of a stack without a bar instead of <c>MathLeading</c>.</summary>
    public bool TableRowsKeepStackGap { get; init; } = true;

    /// <summary>Gets the indent of the continuation lines of a broken equation, in twips.</summary>
    public int ContinuationIndentTwips { get; init; }
}
