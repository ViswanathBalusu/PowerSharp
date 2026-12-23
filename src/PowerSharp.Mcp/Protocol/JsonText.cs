// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Unicode;

namespace PowerSharp.Mcp.Protocol;

/// <summary>Finds JSON that is valid by its grammar and still has no single meaning: broken Unicode, and names that a lenient reader takes for the same.</summary>
internal static class JsonText
{
    private const int EscapeLength = 6;

    /// <summary>Tells whether the bytes are UTF-8 and no escape stands for half a character. The reader of .NET throws only when somebody asks for such a string.</summary>
    internal static bool IsUnicode(ReadOnlySpan<byte> json)
    {
        if (!Utf8.IsValid(json))
        {
            return false;
        }

        while (json.IndexOf((byte)'\\') is int slash and >= 0)
        {
            json = json[slash..];
            if (json.Length < 2)
            {
                return false;
            }

            if (json[1] != 'u')
            {
                json = json[2..];
                continue;
            }

            if (!TryReadUnit(json, out char unit) || char.IsLowSurrogate(unit))
            {
                return false;
            }

            json = json[EscapeLength..];
            if (char.IsHighSurrogate(unit))
            {
                if (!TryReadUnit(json, out char low) || !char.IsLowSurrogate(low))
                {
                    return false;
                }

                json = json[EscapeLength..];
            }
        }

        return true;
    }

    /// <summary>
    /// Tells whether an object of a message has two names that differ only in case, so that two readers can see two different messages. The arguments of a
    /// tool are left out: they are data, and the schema of the tool decides about them.
    /// </summary>
    internal static bool HasAmbiguousNames(JsonElement message)
    {
        return HasAmbiguousNames(message, depth: 0);
    }

    private static bool HasAmbiguousNames(JsonElement value, int depth)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in value.EnumerateArray())
            {
                if (HasAmbiguousNames(item, depth + 1))
                {
                    return true;
                }
            }
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty member in value.EnumerateObject())
            {
                if (!names.Add(member.Name) || (!(depth == 1 && member.NameEquals("arguments")) && HasAmbiguousNames(member.Value, depth + 1)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryReadUnit(ReadOnlySpan<byte> json, out char unit)
    {
        unit = default;
        if (json.Length < EscapeLength || json[0] != '\\' || json[1] != 'u' || !ushort.TryParse(json[2..EscapeLength], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort value))
        {
            return false;
        }

        unit = (char)value;
        return true;
    }
}
