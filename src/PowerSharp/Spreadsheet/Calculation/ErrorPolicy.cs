// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// The error model of the formula engine (spec 16 section 6.12.7, FR-CHM-322, FR-CHM-323): the file literal of each <see cref="CellError"/>, the
/// reading of those literals, which errors evaluation may produce, and the normalization that every value goes through before it is committed.
/// </summary>
/// <remarks>
/// <para>
/// The ten errors. Evaluation produces nine of them: <c>#NULL!</c>, <c>#DIV/0!</c>, <c>#VALUE!</c>, <c>#REF!</c>, <c>#NAME?</c>, <c>#NUM!</c>,
/// <c>#N/A</c>, <c>#SPILL!</c> and <c>#CALC!</c>. <c>#GETTING_DATA</c> is read from files and kept (a formula that reads such a cell propagates it, as
/// it does every error) but nothing in the engine makes it, so <see cref="IsProducible"/> is <see langword="false"/> for it. The literals are the
/// strings of the file format (<c>c@t="e"</c>), of formula text and of criteria; this class holds the one table of them, in the order of
/// <see cref="CellError"/>, so that the reader, the writer, the tokenizer and the functions agree.
/// </para>
/// <para>
/// Normalization. <see cref="Normalize(CellValue)"/> is applied to every value that a formula computes, as the last step before the value goes into
/// the pending buffer of a recalculation: NaN and the infinities become <c>#NUM!</c>, negative zero becomes zero, and a text of more than 32,767
/// UTF-16 code units becomes <c>#VALUE!</c> (FR-CHM-322, FR-CHM-308). The operators and functions apply the same rules where they compute a number
/// (<c>Coercion.NumberResult</c>), so this is the guarantee at the boundary and not a second implementation.
/// </para>
/// <para>
/// Exceptions. A formula never throws: every error is a value. A recalculation throws only for caller errors (a cancelled token, a null argument) and
/// <see cref="FormulaCircularReferenceException"/> under <c>ThrowOnCircularReference</c> (FR-CHM-321). Every other problem in a loaded file, such as
/// formula text that does not parse (PS1620), a function outside the supported set (PS1610) or a circular reference that is not thrown (PS1611), is
/// reported as a diagnostic and the cell keeps its cached value (FR-CHM-313, FR-CHM-323).
/// </para>
/// </remarks>
internal static class ErrorPolicy
{
    // The index of each literal is the value of its CellError.
    private static readonly string[] s_literals =
    [
        "#NULL!",
        "#DIV/0!",
        "#VALUE!",
        "#REF!",
        "#NAME?",
        "#NUM!",
        "#N/A",
        "#GETTING_DATA",
        "#SPILL!",
        "#CALC!",
    ];

    /// <summary>Gets the number of errors, which is the number of members of <see cref="CellError"/>.</summary>
    internal static int Count => s_literals.Length;

    /// <summary>Gets the file literal of an error.</summary>
    /// <param name="error">The error.</param>
    /// <returns>For example <c>#DIV/0!</c>; <c>#CALC!</c> for a value that is not a member of <see cref="CellError"/>.</returns>
    internal static string Literal(CellError error)
    {
        return (uint)error < (uint)s_literals.Length ? s_literals[(int)error] : s_literals[(int)CellError.Calc];
    }

    /// <summary>Tells whether evaluation may produce an error: every error except <c>#GETTING_DATA</c>, which is only read and kept (FR-CHM-322).</summary>
    /// <param name="error">The error.</param>
    /// <returns><see langword="true"/> for the nine errors that evaluation produces.</returns>
    internal static bool IsProducible(CellError error)
    {
        return (uint)error < (uint)s_literals.Length && error != CellError.GettingData;
    }

    /// <summary>Reads an error literal that makes up the whole text.</summary>
    /// <param name="text">The text, such as <c>#N/A</c>.</param>
    /// <param name="comparison">How the letters are compared: ordinal for the file format, ignoring case for formula text and criteria.</param>
    /// <param name="error">The error.</param>
    /// <returns><see langword="true"/> when the text is exactly one of the ten literals.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, StringComparison comparison, out CellError error)
    {
        if (TryMatchPrefix(text, comparison, out int length, out error) && length == text.Length)
        {
            return true;
        }

        error = CellError.Null;
        return false;
    }

    /// <summary>Reads an error literal at the start of a text, as the tokenizer does where a <c>#</c> starts a token.</summary>
    /// <param name="text">The text from the position of the <c>#</c>.</param>
    /// <param name="comparison">How the letters are compared.</param>
    /// <param name="length">The length of the literal.</param>
    /// <param name="error">The error.</param>
    /// <returns><see langword="true"/> when the text starts with one of the ten literals.</returns>
    internal static bool TryMatchPrefix(ReadOnlySpan<char> text, StringComparison comparison, out int length, out CellError error)
    {
        for (int i = 0; i < s_literals.Length; i++)
        {
            if (text.StartsWith(s_literals[i], comparison))
            {
                length = s_literals[i].Length;
                error = (CellError)i;
                return true;
            }
        }

        length = 0;
        error = CellError.Null;
        return false;
    }

    /// <summary>
    /// Settles a value that a formula computed (FR-CHM-322): a number that is NaN or infinite is <c>#NUM!</c>, negative zero is zero, and a text longer
    /// than 32,767 UTF-16 code units is <c>#VALUE!</c>. Any other value is returned as it is, errors included.
    /// </summary>
    /// <param name="computed">The computed value.</param>
    /// <returns>The value to commit.</returns>
    internal static CellValue Normalize(CellValue computed)
    {
        switch (computed.Kind)
        {
            case CellValueKind.Number:
                return double.IsFinite(computed.Number) && !IsNegativeZero(computed.Number) ? computed : Coercion.NumberResult(computed.Number);
            case CellValueKind.Text when computed.Text is { Length: > Coercion.MaxTextLength }:
                return CellValue.FromError(CellError.Value);
            default:
                return computed;
        }
    }

    private static bool IsNegativeZero(double number)
    {
        return number == 0d && double.IsNegative(number);
    }
}
