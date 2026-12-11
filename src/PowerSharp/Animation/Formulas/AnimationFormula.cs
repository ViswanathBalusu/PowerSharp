// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Animation.Formulas;

/// <summary>
/// Why a formula text was rejected (spec 20 section 6.6, FR-ANI-235): where, and in words. The reader of a file reports it as PS2006
/// and keeps the raw text.
/// </summary>
/// <param name="Position">The zero-based UTF-16 offset in the text where the problem was detected.</param>
/// <param name="Message">What is wrong, in a sentence without the position.</param>
/// <param name="IsLimitExceeded"><see langword="true"/> when the text may be well formed but is longer or nests deeper than the limit allows.</param>
public readonly record struct FormulaParseError(int Position, string Message, bool IsLimitExceeded);

/// <summary>
/// A formula of an animation (<c>fmla</c> of <c>p:anim</c> and <c>p:tav</c>, and the expression-valued strings of numeric behaviors;
/// spec 20 section 6.6, FR-ANI-235, FR-ANI-236, FR-ANI-430): the immutable syntax tree of the grammar of section 6.6 with the exact
/// text it was parsed from.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ToString"/> returns the raw text, so that a formula that was not changed is written as it was read; the canonical form of
/// the tree is <see cref="ToCanonicalString"/>. Formulas are equal when their trees are equal, whatever the spelling of the text.
/// </para>
/// <para>
/// A formula that parses but uses a name that the grammar does not define is not <see cref="IsSupported"/>: the engine skips the
/// behavior (FR-ANI-433) and the text is kept. A formula that does not parse, or is longer or nests deeper than the limits, is rejected
/// with the position of the problem; the reader of a file reports PS2006 and keeps the raw text (FR-ANI-235). Parsing takes time linear
/// in the length of the text.
/// </para>
/// </remarks>
public sealed class AnimationFormula : IEquatable<AnimationFormula>
{
    /// <summary>The default limit of the length of a formula in characters, 4,096 (FR-ANI-800).</summary>
    public const int DefaultMaxLength = 4096;

    /// <summary>The default limit of the nesting depth, and the height of the tree, 256 (FR-ANI-801).</summary>
    public const int DefaultMaxDepth = 256;

    private AnimationFormula(string rawText, FormulaNode root, bool isSupported)
    {
        RawText = rawText;
        Root = root;
        IsSupported = isSupported;
    }

    /// <summary>Gets the exact text that the formula was parsed from.</summary>
    public string RawText { get; }

    /// <summary>Gets the root of the syntax tree.</summary>
    public FormulaNode Root { get; }

    /// <summary>Gets a value indicating whether every variable and function of the formula is one of the grammar. A formula with another name is kept but not evaluated (FR-ANI-433).</summary>
    public bool IsSupported { get; }

    /// <summary>Parses a formula with the default limits.</summary>
    /// <param name="text">The formula text, for example <c>#ppt_y+sin(pi*$)*0.1</c>.</param>
    /// <returns>The formula, whose <see cref="ToString"/> is <paramref name="text"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="text"/> is not a formula or exceeds a limit; the message names the position.</exception>
    public static AnimationFormula Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (TryParse(text, DefaultMaxLength, DefaultMaxDepth, out AnimationFormula? formula, out FormulaParseError error))
        {
            return formula;
        }

        throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"The formula is not valid at position {error.Position}: {error.Message}"));
    }

    /// <summary>Tries to parse a formula with the default limits.</summary>
    /// <param name="text">The formula text.</param>
    /// <param name="formula">The formula, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a formula within the limits.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out AnimationFormula? formula)
    {
        return TryParse(text, DefaultMaxLength, DefaultMaxDepth, out formula, out _);
    }

    /// <summary>Tries to parse a formula.</summary>
    /// <param name="text">The formula text.</param>
    /// <param name="maxLength">The longest text in characters; a longer one is rejected (FR-ANI-800).</param>
    /// <param name="maxDepth">The deepest nesting of parentheses, calls and powers, and the tallest tree; a deeper one is rejected (FR-ANI-801).</param>
    /// <param name="formula">The formula, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="error">The position and the reason of the failure, or the default value when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a formula within the limits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> or <paramref name="maxDepth"/> is negative or zero.</exception>
    public static bool TryParse([NotNullWhen(true)] string? text, int maxLength, int maxDepth, [NotNullWhen(true)] out AnimationFormula? formula, out FormulaParseError error)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        formula = null;
        if (text is null)
        {
            error = new FormulaParseError(0, "The formula text is missing.", false);
            return false;
        }

        if (text.Length > maxLength)
        {
            error = new FormulaParseError(maxLength, "The formula is longer than " + maxLength.ToString(CultureInfo.InvariantCulture) + " characters.", true);
            return false;
        }

        if (!FormulaParser.TryParse(text, maxDepth, out FormulaNode? root, out bool hasUnknownName, out error))
        {
            return false;
        }

        formula = new AnimationFormula(text, root, !hasUnknownName);
        return true;
    }

    /// <summary>Returns whether another formula has an equal tree, whatever the text it was parsed from.</summary>
    /// <param name="other">The other formula.</param>
    /// <returns><see langword="true"/> when the trees are equal.</returns>
    public bool Equals(AnimationFormula? other)
    {
        return other is not null && Root.Equals(other.Root);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as AnimationFormula);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return Root.GetHashCode();
    }

    /// <summary>Returns the text that is written to the file: the exact text that the formula was parsed from (FR-ANI-236).</summary>
    /// <returns>The raw text.</returns>
    public override string ToString()
    {
        return RawText;
    }

    /// <summary>Returns the canonical text of the tree: no white space, the shortest digits that round-trip a number and only the parentheses that the grammar needs.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public string ToCanonicalString()
    {
        return Root.ToString();
    }
}
