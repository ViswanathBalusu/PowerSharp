// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The literal errors of spec 04 section 12.3 (FR-CORE-326): the codes <c>PSA0401</c> to <c>PSA0410</c> with what is allowed and a hint.
/// The JSON Pointer of the value is added where the value is read.
/// </summary>
internal static class LiteralErrors
{
    internal const string InvalidLength = "PSA0401";
    internal const string InvalidAngle = "PSA0402";
    internal const string InvalidRatio = "PSA0403";
    internal const string InvalidColor = "PSA0404";
    internal const string UnknownName = "PSA0405";
    internal const string SlotNotAvailable = "PSA0406";
    internal const string OutOfRange = "PSA0407";
    internal const string UnitNotAllowed = "PSA0408";
    internal const string InvalidCall = "PSA0409";
    internal const string TooLong = "PSA0410";

    private const string Undecodable = "\uFFFD";

    /// <summary>Makes the failure of a literal that is longer than 1,024 characters (FR-CORE-341).</summary>
    /// <param name="type">The literal type: <c>length</c>, <c>angle</c>, <c>ratio</c> or <c>color</c>.</param>
    /// <param name="count">The number of characters, or of bytes of a string that was not read.</param>
    /// <param name="unit">What <paramref name="count"/> counts.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure LongerThanAllowed(string type, int count, string unit = "characters")
    {
        string size = count.ToString(CultureInfo.InvariantCulture) + " " + unit;
        return new ValueFailure(
            TooLong,
            "The " + type + " literal has " + size + "; a literal has at most 1,024 characters.",
            ["at most 1,024 characters"],
            size,
            "Write the " + type + " as a short literal.");
    }

    /// <summary>Makes the failure of a theme slot that the deck does not have.</summary>
    /// <param name="slot">The slot that was asked for, already sanitized.</param>
    /// <param name="defined">The slots the deck defines.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure MissingSlot(string slot, IReadOnlyList<string> defined)
    {
        var suggestions = new NameSuggestions();
        foreach (string candidate in defined)
        {
            suggestions.Offer(candidate, slot);
        }

        string[] nearest = suggestions.ToArray();
        return new ValueFailure(
            SlotNotAvailable,
            "The theme of this deck has no color slot '" + slot + "'.",
            defined,
            slot,
            nearest.Length > 0 ? "Use the slot '" + nearest[0] + "'." : "Use one of the slots the deck defines.");
    }

    /// <summary>
    /// Gets the text of a JSON string. A string that is not valid Unicode, such as <c>"\ud800"</c>, gives U+FFFD, which is in no literal, so that
    /// it is reported like any other text that is not one.
    /// </summary>
    /// <param name="value">The string.</param>
    /// <returns>The text.</returns>
    internal static string TextOf(JsonElement value)
    {
        try
        {
            return value.GetString() ?? string.Empty;
        }
        catch (InvalidOperationException)
        {
            return Undecodable;
        }
    }

    /// <summary>Gets the name of a member, or U+FFFD for one that is not valid Unicode.</summary>
    /// <param name="member">The member.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(JsonProperty member)
    {
        try
        {
            return member.Name;
        }
        catch (InvalidOperationException)
        {
            return Undecodable;
        }
    }

    /// <summary>Gets the JSON of a value for a message, short and without characters that could mislead.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    internal static string RawOf(JsonElement value)
    {
        try
        {
            return MessageText.Sanitize(value.GetRawText());
        }
        catch (InvalidOperationException)
        {
            return Undecodable;
        }
    }

    /// <summary>Names the JSON type of a value for a message.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    internal static string KindName(JsonValueKind kind)
    {
        return kind switch
        {
            JsonValueKind.Object => "object",
            JsonValueKind.Array => "array",
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            _ => "null",
        };
    }
}
