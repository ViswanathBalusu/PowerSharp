// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    /// <summary>Parses an <c>xsd:boolean</c> (FR-CORE-232).</summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: exactly "true", "false", "1" or "0", case-sensitive.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0414): anything else, including "TRUE", "True", "yes", "on", "t" and "2".</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<bool> ParseBoolean(ReadOnlySpan<char> s)
    {
        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<bool>.Empty();
        }

        if (TryParseXsdBoolean(text, out bool value))
        {
            return ValueParseResult<bool>.Ok(value);
        }

        return ValueParseResult<bool>.Invalid(ValueDiagnosticCodes.InvalidBoolean);
    }

    /// <summary>Parses an <c>ST_OnOff</c> value (FR-CORE-233): the <c>xsd:boolean</c> values plus "on" and "off".</summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <param name="syntax">The syntax of the package. Strict schemas define <c>ST_OnOff</c> as <c>xsd:boolean</c> only.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: "true", "false", "1" or "0"; with <see cref="OoxmlValueSyntax.Transitional"/> also "on" and "off".</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412): "on" or "off" with <see cref="OoxmlValueSyntax.Strict"/>. The value is the one a Transitional reader would read.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0414): anything else, including "On", "ON", "yes" and "TRUE".</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="syntax"/> is not a defined member.</exception>
    public static ValueParseResult<bool> ParseOnOff(ReadOnlySpan<char> s, OoxmlValueSyntax syntax)
    {
        if (syntax != OoxmlValueSyntax.Transitional && syntax != OoxmlValueSyntax.Strict)
        {
            throw new ArgumentOutOfRangeException(nameof(syntax), syntax, "The value is not an OoxmlValueSyntax member.");
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<bool>.Empty();
        }

        if (TryParseXsdBoolean(text, out bool value))
        {
            return ValueParseResult<bool>.Ok(value);
        }

        bool on = text.SequenceEqual("on");
        if (on || text.SequenceEqual("off"))
        {
            if (syntax == OoxmlValueSyntax.Transitional)
            {
                return ValueParseResult<bool>.Ok(on);
            }

            return new ValueParseResult<bool>(on, ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue);
        }

        return ValueParseResult<bool>.Invalid(ValueDiagnosticCodes.InvalidBoolean);
    }

    /// <summary>Parses a VML <c>ST_TrueFalse</c> or <c>ST_TrueFalseBlank</c> value (FR-CORE-234).</summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <param name="allowBlank"><see langword="true"/> for <c>ST_TrueFalseBlank</c>, where the empty string is a value of its own.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: "t", "true" (<see langword="true"/>), "f" or "false" (<see langword="false"/>), or, when <paramref name="allowBlank"/> is set, the empty text, whose value is <see langword="null"/>.</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412): "True" or "False", which Office writes in legacy files.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0414): anything else, including "1", "0", "TRUE", "T" and "yes".</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace and <paramref name="allowBlank"/> is not set (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<bool?> ParseVmlTrueFalse(ReadOnlySpan<char> s, bool allowBlank)
    {
        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return allowBlank ? ValueParseResult<bool?>.Ok(null) : ValueParseResult<bool?>.Empty();
        }

        if (text.SequenceEqual("t") || text.SequenceEqual("true"))
        {
            return ValueParseResult<bool?>.Ok(true);
        }

        if (text.SequenceEqual("f") || text.SequenceEqual("false"))
        {
            return ValueParseResult<bool?>.Ok(false);
        }

        if (text.SequenceEqual("True"))
        {
            return new ValueParseResult<bool?>(true, ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue);
        }

        if (text.SequenceEqual("False"))
        {
            return new ValueParseResult<bool?>(false, ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue);
        }

        return ValueParseResult<bool?>.Invalid(ValueDiagnosticCodes.InvalidBoolean);
    }

    private static bool TryParseXsdBoolean(ReadOnlySpan<char> text, out bool value)
    {
        if (text.SequenceEqual("true") || text.SequenceEqual("1"))
        {
            value = true;
            return true;
        }

        if (text.SequenceEqual("false") || text.SequenceEqual("0"))
        {
            value = false;
            return true;
        }

        value = false;
        return false;
    }
}
