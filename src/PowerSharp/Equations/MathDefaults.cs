// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>Where a line of math breaks at a binary operator (<c>m:brkBin</c>, spec 19 section 6.1).</summary>
internal enum MathBinaryBreak
{
    /// <summary>The line breaks before the operator, so that the operator begins the next line.</summary>
    Before,

    /// <summary>The line breaks after the operator.</summary>
    After,

    /// <summary>The line breaks at the operator and the operator is repeated on the next line.</summary>
    Repeat,
}

/// <summary>
/// What the chain of chapter 11 supplies for a math run when the run's own <c>a:rPr</c> declares nothing: the values the run would have
/// as ordinary text at its position. A member is <see langword="null"/> when the chain has no value for it.
/// </summary>
/// <param name="Typeface">The effective Latin typeface, or <see langword="null"/> when the chain supplies none.</param>
/// <param name="Size">The effective size, or <see langword="null"/>.</param>
/// <param name="Bold">The effective bold flag, or <see langword="null"/>.</param>
/// <param name="Italic">The effective italic flag, or <see langword="null"/>.</param>
internal readonly record struct InheritedRunFormatting(string? Typeface, Length? Size, bool? Bold, bool? Italic);

/// <summary>The effective character formatting of a math run (FR-MTH-013).</summary>
/// <param name="Typeface">The effective Latin typeface; never empty.</param>
/// <param name="Size">The effective size, or <see langword="null"/> when neither the run nor the chain declares one.</param>
/// <param name="Bold">The effective bold flag.</param>
/// <param name="Italic">The effective italic flag.</param>
internal readonly record struct MathRunFormatting(string Typeface, Length? Size, bool Bold, bool Italic);

/// <summary>
/// The document-level defaults of math and the resolution of effective values (spec 19 section 6.1, FR-MTH-013).
/// </summary>
/// <remarks>
/// <para>
/// PresentationML has no <c>m:mathPr</c>, so PowerSharp fixes the values that Word would take from it; they are the constants here. The
/// defaults of the structures themselves (spec 19 section 5.2) live with each structure as its <c>Effective</c> properties; this class
/// holds the defaults that belong to no structure, and the one rule that crosses structures, the limit location of an n-ary operator.
/// </para>
/// <para>
/// The effective formatting of a math run comes from the chain of chapter 11 with the run's <c>a:rPr</c> as the declared level
/// (<see cref="ResolveRunFormatting"/>): a value the run declares wins, then the value the chain supplies for the run's position, then
/// the math font. The chain itself (T11.03.01) is not part of the math model, so its answer is passed in as
/// <see cref="InheritedRunFormatting"/> by the code that has the position (layout, agent views); a theme reference such as
/// <c>+mn-lt</c> is resolved by that chain, not here.
/// </para>
/// </remarks>
internal static class MathDefaults
{
    /// <summary>The math font of runs that PowerSharp creates (FR-MTH-054); other runs have their effective typeface.</summary>
    internal const string MathFont = "Cambria Math";

    /// <summary>Gets the fonts with a <c>MATH</c> table that layout falls back to, in order (spec 19 section 6.7).</summary>
    internal static string[] FallbackMathFonts =>
    [
        MathFont,
        "STIX Two Math",
        "Latin Modern Math",
        "XITS Math",
        "Libertinus Math",
        "TeX Gyre Termes Math",
        "TeX Gyre Pagella Math",
        "Fira Math",
        "Noto Sans Math",
        "Asana Math",
    ];

    /// <summary>
    /// Tells by its name whether a typeface is a font for math: those of <see cref="FallbackMathFonts"/> and most others have the word Math in it.
    /// </summary>
    /// <param name="typeface">The name of the font.</param>
    /// <returns><see langword="true"/> for a math font.</returns>
    internal static bool IsMathFont(string typeface)
    {
        ArgumentNullException.ThrowIfNull(typeface);
        return Array.Exists(typeface.Split(' ', '-'), static word => word.Equals("Math", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Where a line breaks at a binary operator when nothing says otherwise: before the operator.</summary>
    internal const MathBinaryBreak BreakOnBinaryOperator = MathBinaryBreak.Before;

    /// <summary>Whether fractions are set small by default: off.</summary>
    internal const bool SmallFractions = false;

    /// <summary>The left margin of display math, in twips.</summary>
    internal const int LeftMargin = 0;

    /// <summary>The right margin of display math, in twips.</summary>
    internal const int RightMargin = 0;

    /// <summary>The spacing before display math, in twips.</summary>
    internal const int PreSpacing = 0;

    /// <summary>The spacing after display math, in twips.</summary>
    internal const int PostSpacing = 0;

    /// <summary>The spacing between display math paragraphs, in twips.</summary>
    internal const int InterSpacing = 0;

    /// <summary>The spacing within display math paragraphs, in twips.</summary>
    internal const int IntraSpacing = 0;

    /// <summary>Whether math is display math by default: on, an <c>m:oMathPara</c> is display math.</summary>
    internal const bool DisplayDefault = true;

    /// <summary>The justification of display math that declares none: <see cref="MathJustification.CenterGroup"/>.</summary>
    internal const MathJustification Justification = MathJustification.CenterGroup;

    /// <summary>The indent of wrapped lines, in twips: 1440, one inch.</summary>
    internal const int WrapIndent = 1440;

    /// <summary>The size of an argument that declares none (<c>m:argSz</c> absent): 0, the size of its context.</summary>
    internal const int ArgumentSize = 0;

    /// <summary>
    /// Returns the limit location an n-ary operator takes when <c>m:limLoc</c> is absent: subscript and superscript for an integral
    /// operator (U+222B to U+2233, U+2A0B to U+2A1C), under and over for every other operator.
    /// </summary>
    /// <param name="operatorCharacter">The operator character; <see langword="null"/> stands for the default operator U+222B, the empty string for an operator without a glyph.</param>
    /// <returns>The location.</returns>
    internal static MathLimitLocation NaryLimitLocation(string? operatorCharacter)
    {
        return MathNary.DefaultLimitLocation(operatorCharacter ?? MathNary.DefaultOperator);
    }

    /// <summary>
    /// Resolves the effective formatting of a math run: the run's <c>a:rPr</c> is the declared level, the chain of chapter 11 is the level
    /// behind it, and the math font is the last resort for the typeface (FR-MTH-013, FR-MTH-054).
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="inherited">What the chain of chapter 11 supplies for the run's position.</param>
    /// <returns>The effective formatting.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    internal static MathRunFormatting ResolveRunFormatting(MathRun run, InheritedRunFormatting inherited)
    {
        ArgumentNullException.ThrowIfNull(run);
        RunProperties? declared = run.DeclaredDrawingProperties;

        // A typeface that a file declares as empty (SR-TXT-100) names no font, so it does not stop the walk.
        string typeface = declared?.Latin?.Typeface is { Length: > 0 } own ? own
            : inherited.Typeface is { Length: > 0 } fromChain ? fromChain
            : MathFont;
        return new MathRunFormatting(
            typeface,
            declared?.Size ?? inherited.Size,
            declared?.Bold ?? inherited.Bold ?? false,
            declared?.Italic ?? inherited.Italic ?? false);
    }
}
