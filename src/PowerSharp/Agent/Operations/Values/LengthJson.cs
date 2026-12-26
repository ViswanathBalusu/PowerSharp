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
    public const int MaxTextLength = UnitLiterals.MaxTextLength;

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

        if (UnitLiterals.TryResolvePercent(_percent, new ReferenceDimension(reference), out result, out ValueFailure? failure))
        {
            return true;
        }

        context.Report(failure.Code, relativePointer, PsaCodes.Format(failure.Code, failure.Detail + " The value is at " + context.JsonPointerFor(relativePointer) + "."), null, failure.Expected, failure.Found, failure.Hint);
        return false;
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
        if (!UnitLiterals.TryParseLength(text, out Length length, out Ratio? percent, out failure))
        {
            value = null;
            return false;
        }

        value = percent is { } ratio ? FromPercent(ratio) : FromLength(length);
        return true;
    }
}
