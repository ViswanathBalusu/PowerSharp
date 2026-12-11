// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Animation;

// The text of the timing simple types (ST_TLTime, repeatCount, ST_TLTimeAnimateValueTime), shared by TimeValue, RepeatCount and KeyTime.
//
//   timing-text = "indefinite" / [ "+" ] 1*DIGIT          (xsd:unsignedInt lexical form; leading zeros are allowed)
//
// The text is ASCII and independent of the culture. Leading and trailing XML whitespace (space, tab, CR, LF) is ignored on input, as
// xsd:whitespace="collapse" does. The token "indefinite" is case-sensitive, like every XSD enumeration value.
internal static class TimingText
{
    /// <summary>The text of an indefinite value.</summary>
    internal const string Indefinite = "indefinite";

    /// <summary>Why a text is not a timing value.</summary>
    internal enum Failure
    {
        /// <summary>No failure.</summary>
        None,

        /// <summary>The text is not <c>indefinite</c> or an unsigned decimal integer.</summary>
        Malformed,

        /// <summary>The text is an unsigned decimal integer above the limit of the type.</summary>
        OutOfRange,
    }

    /// <summary>Reads <c>indefinite</c> or an unsigned decimal integer not above <paramref name="maximum"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maximum">The largest accepted integer.</param>
    /// <param name="indefinite">Whether the text is <c>indefinite</c>.</param>
    /// <param name="value">The integer, or zero for <c>indefinite</c> and for a failure.</param>
    /// <returns>The reason the text is not accepted, or <see cref="Failure.None"/>.</returns>
    internal static Failure TryParse(ReadOnlySpan<char> text, uint maximum, out bool indefinite, out uint value)
    {
        indefinite = false;
        value = 0;

        ReadOnlySpan<char> body = text.Trim(" \t\r\n");
        if (body.SequenceEqual(Indefinite))
        {
            indefinite = true;
            return Failure.None;
        }

        if (!body.IsEmpty && body[0] == '+')
        {
            body = body.Slice(1);
        }

        if (body.IsEmpty)
        {
            return Failure.Malformed;
        }

        ulong accumulated = 0;
        bool tooLarge = false;
        foreach (char c in body)
        {
            if (c is < '0' or > '9')
            {
                return Failure.Malformed;
            }

            if (!tooLarge)
            {
                accumulated = (accumulated * 10) + (ulong)(c - '0');
                tooLarge = accumulated > maximum;
            }
        }

        if (tooLarge)
        {
            return Failure.OutOfRange;
        }

        value = (uint)accumulated;
        return Failure.None;
    }

    /// <summary>Creates the exception of a text that is not accepted.</summary>
    /// <param name="text">The text.</param>
    /// <param name="typeName">The name of the model type.</param>
    /// <param name="failure">The reason.</param>
    /// <param name="limit">The description of the accepted range, for the message of <see cref="Failure.OutOfRange"/>.</param>
    /// <returns>The exception to throw.</returns>
    internal static FormatException CreateException(ReadOnlySpan<char> text, string typeName, Failure failure, string limit)
    {
        string shown = text.Length > 40 ? string.Concat(text.Slice(0, 40), "...") : text.ToString();
        return failure == Failure.OutOfRange
            ? new FormatException("The text '" + shown + "' is above the limit of " + typeName + ": " + limit + ".")
            : new FormatException("The text '" + shown + "' is not a " + typeName + ": expected 'indefinite' or an unsigned decimal integer.");
    }

    /// <summary>Checks a format string: only the default form is defined.</summary>
    /// <param name="format">The format string.</param>
    /// <param name="typeName">The name of the model type.</param>
    /// <exception cref="FormatException"><paramref name="format"/> is not empty and not <c>G</c>.</exception>
    internal static void CheckFormat(ReadOnlySpan<char> format, string typeName)
    {
        if (!format.IsEmpty && !format.SequenceEqual("G"))
        {
            throw new FormatException("The format '" + format.ToString() + "' is not supported by " + typeName + "; use null, an empty string or 'G'.");
        }
    }

    /// <summary>Writes <c>indefinite</c> or the decimal digits of <paramref name="value"/> as UTF-16.</summary>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="indefinite">Whether to write <c>indefinite</c>.</param>
    /// <param name="value">The integer.</param>
    /// <param name="charsWritten">The number of characters written, or zero when the text does not fit.</param>
    /// <returns><see langword="true"/> when the text fit into <paramref name="destination"/>.</returns>
    internal static bool TryFormat(Span<char> destination, bool indefinite, uint value, out int charsWritten)
    {
        if (indefinite)
        {
            if (Indefinite.AsSpan().TryCopyTo(destination))
            {
                charsWritten = Indefinite.Length;
                return true;
            }

            charsWritten = 0;
            return false;
        }

        return value.TryFormat(destination, out charsWritten, default, CultureInfo.InvariantCulture);
    }

    /// <summary>Writes <c>indefinite</c> or the decimal digits of <paramref name="value"/> as UTF-8.</summary>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="indefinite">Whether to write <c>indefinite</c>.</param>
    /// <param name="value">The integer.</param>
    /// <param name="bytesWritten">The number of bytes written, or zero when the text does not fit.</param>
    /// <returns><see langword="true"/> when the text fit into <paramref name="destination"/>.</returns>
    internal static bool TryFormat(Span<byte> destination, bool indefinite, uint value, out int bytesWritten)
    {
        if (indefinite)
        {
            if ("indefinite"u8.TryCopyTo(destination))
            {
                bytesWritten = Indefinite.Length;
                return true;
            }

            bytesWritten = 0;
            return false;
        }

        return value.TryFormat(destination, out bytesWritten, default, CultureInfo.InvariantCulture);
    }

    /// <summary>Returns the text of <c>indefinite</c> or of an integer.</summary>
    /// <param name="indefinite">Whether to return <c>indefinite</c>.</param>
    /// <param name="value">The integer.</param>
    /// <returns>The text.</returns>
    internal static string ToText(bool indefinite, uint value)
    {
        return indefinite ? Indefinite : value.ToString(CultureInfo.InvariantCulture);
    }
}
