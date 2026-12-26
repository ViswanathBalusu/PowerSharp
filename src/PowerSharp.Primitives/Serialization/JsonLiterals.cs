// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Primitives;

/// <summary>What the converters of the literals of spec 04 section 6.13 share: the text of a string and the exceptions for a value that is not one.</summary>
internal static class JsonLiterals
{
    // A JSON string escapes a character in at most six bytes (\uXXXX), so a longer string is over the limit of characters before it is decoded.
    private const int MaxRawBytes = 6 * ColorText.MaxLiteralLength;

    /// <summary>Reads the string at the reader, which is at most 1,024 characters long (FR-CORE-341).</summary>
    /// <param name="reader">The reader, at a string.</param>
    /// <param name="type">The name of the literal for a message.</param>
    /// <returns>The text.</returns>
    /// <exception cref="JsonException">The string is longer, or is not valid Unicode.</exception>
    internal static string ReadText(ref Utf8JsonReader reader, string type)
    {
        long raw = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        try
        {
            if (raw <= MaxRawBytes && reader.GetString() is { Length: <= ColorText.MaxLiteralLength } text)
            {
                return text;
            }
        }
        catch (InvalidOperationException exception)
        {
            // Half a surrogate pair, or bytes that are not UTF-8.
            throw new JsonException("The text of a " + type + " literal is not valid Unicode.", exception);
        }

        throw new JsonException("A " + type + " literal has at most 1,024 characters.");
    }

    /// <summary>Makes the exception for a JSON value of a type that a literal does not have.</summary>
    /// <param name="type">The name of the literal.</param>
    /// <param name="expected">What it is in JSON.</param>
    /// <param name="found">The token that was found.</param>
    /// <returns>The exception.</returns>
    internal static JsonException WrongType(string type, string expected, JsonTokenType found)
    {
        string name = found switch
        {
            JsonTokenType.StartObject => "an object",
            JsonTokenType.StartArray => "an array",
            JsonTokenType.String => "a string",
            JsonTokenType.Number => "a number",
            JsonTokenType.True or JsonTokenType.False => "a boolean",
            _ => "null",
        };
        return new JsonException("A" + (type[0] == 'a' ? "n " : " ") + type + " is " + expected + ", not " + name + ".");
    }

    /// <summary>Turns a number of wholes into units, rounded half away from zero, when the result fits in 32 bits.</summary>
    /// <param name="value">The number.</param>
    /// <param name="unitsPerWhole">The units in a whole.</param>
    /// <param name="units">The units.</param>
    /// <returns><see langword="false"/> when the result does not fit.</returns>
    internal static bool TryScale(double value, int unitsPerWhole, out int units)
    {
        double scaled = Math.Round(value * unitsPerWhole, MidpointRounding.AwayFromZero);
        bool fits = scaled is >= int.MinValue and <= int.MaxValue;
        units = fits ? (int)scaled : 0;
        return fits;
    }
}
