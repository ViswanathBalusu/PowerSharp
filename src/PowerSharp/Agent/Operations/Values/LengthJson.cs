// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// A length in an operation, as an agent writes it (spec 09 section 12.3, spec 38 section 6.6, FR-SHP-401, FR-CORE-322): an integer number of
/// EMU, or a string with a number and a unit (<c>emu</c>, <c>pt</c>, <c>in</c>, <c>cm</c>, <c>mm</c>, <c>pc</c>, <c>px</c> at 96 per inch),
/// or a percent of a reference dimension such as the slide width (<c>"50%"</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Use it as the type of an operation member</b>: <c>public LengthJson? X { get; init; }</c> for an optional length, or
/// <c>public required LengthJson Width { get; init; }</c> for a required one. A source-generated context for the operation needs
/// nothing else: the type names its converter (<see cref="LengthJsonConverter"/>) and the schema export writes the shared definition
/// <c>lengthValue</c> for it (FR-AIX-211), which lists the allowed forms. A value that does not parse is rejected when the request is read,
/// with the code <c>PSA0401</c> (not a length), <c>PSA0407</c> (too large) or <c>PSA0410</c> (too long), the JSON Pointer of the value and
/// the accepted forms.
/// </para>
/// <para>
/// <b>A percent is kept as it was written.</b> Reading never needs the slide size: <see cref="IsPercent"/> is <see langword="true"/> and
/// <see cref="Percent"/> holds the ratio. The validator and the applier resolve it when the operation runs, with
/// <see cref="TryResolve"/> (which reports <c>PSA0408</c> when the member has no reference dimension) or <see cref="Resolve"/>; the
/// reference is the slide width for <c>x</c> and widths and the slide height for <c>y</c> and heights. Results and <c>DeckView</c> report
/// EMU numbers (FR-SHP-401), so a value is written as an integer number of EMU, or as the canonical percent string for a percent.
/// </para>
/// <para>The type is immutable and safe to use from any thread.</para>
/// </remarks>
[JsonConverter(typeof(LengthJsonConverter))]
public sealed record LengthJson
{
    /// <summary>The most characters of a length string: 1,024 (FR-CORE-341).</summary>
    public const int MaxTextLength = 1024;

    private const string ExpectedEmu = "an integer number of EMU, such as 914400";
    private const string ExpectedUnit = "a number and a unit (emu, pt, in, cm, mm, pc, px), such as 72pt or 2.54cm";
    private const string ExpectedPercent = "a number and %, a percent of the slide, such as 50%";
    private const string UnitHint = "Write a whole number of EMU (914400 is one inch), or a number with a unit: 72pt, 1in, 2.54cm, 10mm, 6pc or 96px. Use % only where the member says it is a percent of the slide.";

    private static readonly string[] s_expectedAll = [ExpectedEmu, ExpectedUnit, ExpectedPercent];

    private static readonly string[] s_expectedAbsolute = [ExpectedEmu, ExpectedUnit];

    private readonly Length _length;
    private readonly Ratio _percent;
    private readonly bool _isPercent;

    private LengthJson(Length length, Ratio percent, bool isPercent)
    {
        _length = length;
        _percent = percent;
        _isPercent = isPercent;
    }

    /// <summary>Gets a value indicating whether the length is a percent of a reference dimension that <see cref="Resolve"/> takes.</summary>
    public bool IsPercent => _isPercent;

    /// <summary>Gets the length when it is absolute, or <see langword="null"/> for a percent.</summary>
    public Length? AbsoluteLength => _isPercent ? null : _length;

    /// <summary>Gets the percent as a ratio (<c>50%</c> is 0.5) when the length is a percent, or <see langword="null"/> for an absolute length.</summary>
    public Ratio? Percent => _isPercent ? _percent : null;

    /// <summary>Creates an absolute length from a number of EMU.</summary>
    /// <param name="emu">The length in EMU; any value is kept, range checks belong to the operation.</param>
    /// <returns>The length.</returns>
    public static LengthJson FromEmu(long emu)
    {
        return new LengthJson(new Length(emu), default, isPercent: false);
    }

    /// <summary>Creates an absolute length.</summary>
    /// <param name="length">The length; any value is kept, range checks belong to the operation.</param>
    /// <returns>The length.</returns>
    public static LengthJson FromLength(Length length)
    {
        return new LengthJson(length, default, isPercent: false);
    }

    /// <summary>Creates a percent of a reference dimension.</summary>
    /// <param name="percent">The percent as a ratio: 50 percent is 0.5.</param>
    /// <returns>The length.</returns>
    public static LengthJson FromPercent(Ratio percent)
    {
        return new LengthJson(default, percent, isPercent: true);
    }

    /// <summary>Parses the string form of a length: a number with a unit, a percent or a whole number of EMU.</summary>
    /// <param name="text">The text, for example <c>"72pt"</c>, <c>"2.54 cm"</c>, <c>"50%"</c> or <c>"914400"</c>; units are matched without regard to case.</param>
    /// <param name="value">The length, or <see langword="null"/> when the text is not a length.</param>
    /// <returns><see langword="true"/> when the text is a length of at most <see cref="MaxTextLength"/> characters.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out LengthJson? value)
    {
        if (text is null)
        {
            value = null;
            return false;
        }

        return TryParse(text.AsSpan(), out value, out _);
    }

    /// <summary>Takes the length of a reference dimension: an absolute length is returned as it is, a percent is applied to <paramref name="reference"/>.</summary>
    /// <param name="reference">The reference dimension: the slide width for <c>x</c> and widths, the slide height for <c>y</c> and heights.</param>
    /// <returns>The length in EMU, a percent rounded to the nearest EMU with ties away from zero.</returns>
    /// <exception cref="OverflowException">The percent of <paramref name="reference"/> does not fit in 64 bits of EMU.</exception>
    public Length Resolve(Length reference)
    {
        return _isPercent ? _percent.Of(reference) : _length;
    }

    /// <summary>
    /// Takes the length of a reference dimension for a validator or an applier, or reports why that is not possible (spec 04 section 12.3):
    /// <c>PSA0408</c> for a percent when the member has no reference dimension, <c>PSA0407</c> for a result that does not fit.
    /// </summary>
    /// <param name="context">The validation context that collects the error.</param>
    /// <param name="relativePointer">The pointer of the member that holds the length, relative to the operation, such as <c>/width</c>.</param>
    /// <param name="reference">The reference dimension of a percent, or <see langword="null"/> when the member takes no percent.</param>
    /// <param name="result">The length in EMU, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the length could be taken; otherwise an error was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public bool TryResolve(ValidationContext context, string relativePointer, Length? reference, out Length result)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        result = default;
        if (!_isPercent)
        {
            result = _length;
            return true;
        }

        string text = ToString();
        if (reference is null)
        {
            context.Report(
                "PSA0408",
                relativePointer,
                PsaCodes.Format("PSA0408", "The value '" + text + "' at " + context.JsonPointerFor(relativePointer) + " is a percent, and this member has no reference dimension to take a percent of."),
                null,
                s_expectedAbsolute,
                text,
                "Write the length with an absolute unit instead: a whole number of EMU, or a number with emu, pt, in, cm, mm, pc or px, such as 72pt or 1in.");
            return false;
        }

        try
        {
            result = _percent.Of(reference.Value);
            return true;
        }
        catch (OverflowException)
        {
            context.Report(
                "PSA0407",
                relativePointer,
                PsaCodes.Format("PSA0407", "The value '" + text + "' at " + context.JsonPointerFor(relativePointer) + " is a percent of " + reference.Value.Emu.ToString(CultureInfo.InvariantCulture) + " EMU that does not fit in 64 bits."),
                null,
                ["a percent whose result fits in 64 bits of EMU"],
                text,
                "Use a smaller percent.");
            return false;
        }
    }

    /// <summary>Returns the canonical text: the EMU of an absolute length (<c>914400</c>) or a percent (<c>12.5%</c>), independent of the current culture.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return _isPercent ? _percent.ToString() : _length.Emu.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Parses a length string, or describes why it is not one.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The length, or <see langword="null"/> on failure.</param>
    /// <param name="failure">The failure, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out LengthJson? value, [NotNullWhen(false)] out ValueFailure? failure)
    {
        value = null;
        if (text.Length > MaxTextLength)
        {
            failure = TooLong(text.Length);
            return false;
        }

        ReadOnlySpan<char> body = text.Trim(" \t\r\n");
        if (body.IsEmpty)
        {
            failure = Invalid("the text is empty", MessageText.Sanitize(text), s_expectedAll);
            return false;
        }

        if (body[^1] == '%')
        {
            if (Ratio.TryParse(body, null, out Ratio percent))
            {
                value = FromPercent(percent);
                failure = null;
                return true;
            }

            ReadOnlySpan<char> number = body[..^1];
            failure = NumberLength(number) == number.Length && number.Length > 0
                ? OutOfRange("the percent '" + MessageText.Sanitize(body) + "' is too large; a percent is at most 2,147,483%", MessageText.Sanitize(body), "a percent between -2147483% and 2147483%")
                : Invalid(
                    "'" + MessageText.Sanitize(body) + "' is not a percent: write the number directly before % without a space, as in 50% or 12.5%",
                    MessageText.Sanitize(body),
                    s_expectedAll);
            return false;
        }

        if (Length.TryParse(body, null, out Length length))
        {
            value = FromLength(length);
            failure = null;
            return true;
        }

        failure = ClassifyAbsolute(body);
        return false;
    }

    /// <summary>Describes a JSON number that is not an integer number of EMU.</summary>
    /// <param name="rawNumber">The text of the number as written, in UTF-8.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure NumberFailure(ReadOnlySpan<byte> rawNumber)
    {
        string found = MessageText.Sanitize(System.Text.Encoding.UTF8.GetString(rawNumber));
        bool integerForm = rawNumber.IndexOfAny((byte)'.', (byte)'e', (byte)'E') < 0;
        return integerForm
            ? OutOfRange(
                "the number " + found + " does not fit in 64 bits of EMU",
                found,
                "an integer between -9223372036854775808 and 9223372036854775807 EMU")
            : Invalid(
                "the number " + found + " is not an integer: a number is a whole count of EMU, and a fraction or an exponent is not accepted. Write the unit instead, as in 12.5pt",
                found,
                s_expectedAbsolute);
    }

    /// <summary>Describes a JSON value of a type that a length does not have.</summary>
    /// <param name="kind">The JSON type: <c>object</c>, <c>array</c>, <c>boolean</c> or <c>null</c>.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure WrongType(string kind)
    {
        return Invalid("a length is a JSON integer or a string, not " + (kind == "array" || kind == "object" ? "an " : "a ") + kind, kind, s_expectedAll);
    }

    /// <summary>Describes a string that is longer than <see cref="MaxTextLength"/>.</summary>
    /// <param name="length">The number of characters, or an estimate for a string that was not read.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure TooLong(int length)
    {
        return new ValueFailure(
            "PSA0410",
            "The length literal has " + length.ToString(CultureInfo.InvariantCulture) + " characters; a literal has at most 1,024.",
            ["at most 1,024 characters"],
            length.ToString(CultureInfo.InvariantCulture) + " characters",
            "Write the length as a number with a short unit, such as 72pt.");
    }

    private static ValueFailure Invalid(string detail, string found, IReadOnlyList<string> expected)
    {
        return new ValueFailure("PSA0401", detail.EndsWith('.') ? detail : detail + ".", expected, found, UnitHint);
    }

    private static ValueFailure OutOfRange(string detail, string found, string range)
    {
        return new ValueFailure("PSA0407", detail + ".", [range], found, "Use a smaller value.");
    }

    // The number at the start of a length: [+-] digits [. digits] or [+-] . digits; the number of characters, 0 when there is none.
    private static int NumberLength(ReadOnlySpan<char> text)
    {
        int i = 0;
        if (i < text.Length && text[i] is '+' or '-')
        {
            i++;
        }

        int digits = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            i++;
            digits++;
        }

        if (i < text.Length && text[i] == '.')
        {
            int afterPoint = i + 1;
            int fraction = 0;
            while (afterPoint < text.Length && char.IsAsciiDigit(text[afterPoint]))
            {
                afterPoint++;
                fraction++;
            }

            if (digits > 0 || fraction > 0)
            {
                i = afterPoint;
                digits += fraction;
            }
        }

        return digits == 0 ? 0 : i;
    }

    private static bool IsLengthUnit(ReadOnlySpan<char> unit)
    {
        return unit.Equals("emu", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("pt", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("in", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("cm", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("mm", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("pc", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("px", StringComparison.OrdinalIgnoreCase);
    }

    private static ValueFailure ClassifyAbsolute(ReadOnlySpan<char> body)
    {
        string found = MessageText.Sanitize(body);
        int count = NumberLength(body);
        if (count == 0)
        {
            return Invalid("'" + found + "' does not start with a number", found, s_expectedAll);
        }

        ReadOnlySpan<char> rest = body[count..].TrimStart(' ');
        if (rest.IsEmpty)
        {
            if (body[..count].Contains('.'))
            {
                return Invalid(
                    "'" + found + "' has a fraction but no unit: a number without a unit is a whole number of EMU. Write the unit, as in " + found + "pt",
                    found,
                    s_expectedAll);
            }

            return body[0] == '+'
                ? Invalid("'" + found + "' starts with '+', which a number without a unit cannot; write it without the sign", found, s_expectedAll)
                : OutOfRange("'" + found + "' does not fit in 64 bits of EMU", found, "an integer between -9223372036854775808 and 9223372036854775807 EMU");
        }

        if (IsLengthUnit(rest))
        {
            return OutOfRange("'" + found + "' does not fit in 64 bits of EMU", found, "a length that fits in 64 bits of EMU");
        }

        return Invalid(
            "the unit '" + MessageText.Sanitize(rest) + "' in '" + found + "' is not one of emu, pt, in, cm, mm, pc, px or %",
            found,
            s_expectedAll);
    }
}
