// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// The on/off properties of Office Math (<c>CT_OnOff</c> with its <c>m:val</c> attribute of type <c>ST_OnOff</c>, ECMA-376-1 section 22.1.2 and 22.9.2.7; spec 19
/// section 5.1, SR-MTH-009): <c>m:degHide</c>, <c>m:grow</c>, <c>m:noBreak</c>, <c>m:lit</c> and the other flags of the structure and run properties.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <c>on</c>, <c>true</c> and <c>1</c> read as on, <c>off</c>, <c>false</c> and <c>0</c> as off, whatever the conformance class of the package: the math
/// vocabulary of PowerPoint and Word uses all six. Leading and trailing XML white space is ignored. An element without <c>m:val</c> is on, the default of the attribute.
/// Any other value, the empty one included, is not a value of the type: it reads as the default of the attribute, on, and the reader reports PS1907 (spec 19 section 8.1).
/// </para>
/// <para>
/// <b>Writing.</b> Writers write <c>1</c> or <c>0</c> (<see cref="ToToken"/>).
/// </para>
/// </remarks>
internal static class OnOffValue
{
    /// <summary>The local name of the attribute, in the math namespace.</summary>
    internal const string AttributeName = "val";

    /// <summary>The value of an element without <c>m:val</c>, and of one whose <c>m:val</c> is not an <c>ST_OnOff</c> value.</summary>
    internal const bool Default = true;

    /// <summary>Parses an <c>ST_OnOff</c> value.</summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="value">The value, or <see cref="Default"/> when the text is not an <c>ST_OnOff</c> value.</param>
    /// <returns><see langword="true"/> when the text is one of the six values.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, out bool value)
    {
        // The Transitional syntax accepts the six tokens; the Strict one would report on and off as non-canonical, which math does not.
        ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, OoxmlValueSyntax.Transitional);
        if (result.Status == ValueParseStatus.Ok)
        {
            value = result.Value;
            return true;
        }

        value = Default;
        return false;
    }

    /// <summary>
    /// Reads the on/off element that the reader is on: its <c>m:val</c>, or on when it has none (SR-MTH-009). A value that is not an <c>ST_OnOff</c> reads as on with
    /// PS1907. The reader does not move.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static bool Read(MathReadState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        string? text = state.Reader.GetAttribute(AttributeName, MathReader.MathNamespace);
        if (text is null)
        {
            return Default;
        }

        if (TryParse(text, out bool value))
        {
            return value;
        }

        state.ReportRepaired(AttributeName);
        return Default;
    }

    /// <summary>Gets the token that writers write for a value: <c>1</c> or <c>0</c> (SR-MTH-009).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The token.</returns>
    internal static string ToToken(bool value)
    {
        return value ? "1" : "0";
    }
}
