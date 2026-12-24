// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Agents;

/// <summary>Checks of text that comes from outside.</summary>
internal static class HostText
{
    /// <summary>The most characters of an ID that a client or a deployer may choose (FR-AGT-024).</summary>
    internal const int MaxNameLength = 128;

    /// <summary>The most characters that are kept of the name of a file.</summary>
    internal const int MaxFileNameLength = 255;

    /// <summary>Tells whether every surrogate of a text has its other half, so that the text has a UTF-8 form of its own.</summary>
    internal static bool IsWellFormed(ReadOnlySpan<char> value)
    {
        while (!value.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(value, out _, out int consumed) != System.Buffers.OperationStatus.Done)
            {
                return false;
            }

            value = value[consumed..];
        }

        return true;
    }

    /// <summary>Tells whether a text is an ID that a client or a deployer may choose: 1 to 128 ASCII letters, digits, <c>-</c>, <c>_</c> and <c>.</c>.</summary>
    internal static bool IsName(string? value)
    {
        if (value is null || value.Length is 0 or > MaxNameLength)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks a title that a person gave.</summary>
    /// <exception cref="AgentHostException">It is empty, too long, or has characters that are not for display (<c>PSA4110</c>).</exception>
    internal static string RequireTitle(string title, string pointer = "/title")
    {
        title = title.Trim();
        return title.Length is > 0 and <= WorkspaceInfo.MaxTitleLength && IsDisplayable(title)
            ? title
            : throw HostErrors.Rejected("A title has 1 to 200 characters and no control characters.", pointer);
    }

    /// <summary>Makes a title of a text that was not meant as one, or gives <see langword="null"/> when nothing of it is left.</summary>
    internal static string? ToTitle(string? text)
    {
        return Clean(text, WorkspaceInfo.MaxTitleLength);
    }

    /// <summary>Makes a name for people of the name of a file that a client sent: without directories and control characters. It is never used as a path.</summary>
    internal static string? ToFileName(string? text)
    {
        return Clean(text?[(text.LastIndexOfAny(['/', '\\']) + 1)..], MaxFileNameLength);
    }

    /// <summary>Cuts a clean text without tearing a character apart, or gives <see langword="null"/> when nothing of it is left.</summary>
    internal static string? Truncate(string text, int maxLength)
    {
        return Clean(text, maxLength);
    }

    /// <summary>Makes plain text for a person of what a model wrote: line ends stay, everything else that is not for display goes, and it is cut at the length. It is <see langword="null"/> when there is nothing to see.</summary>
    internal static string? ToPlainText(string? text, int maxLength)
    {
        string? clean = Clean(text?.ReplaceLineEndings("\n"), maxLength, hasLines: true);
        return clean?.Any(static c => !char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format) == true ? clean : null;
    }

    /// <summary>Tells whether a value nests no deeper than a limit. A value without members has the depth 1.</summary>
    internal static bool IsWithinDepth(JsonElement value, int limit)
    {
        return limit > 0 && value.ValueKind switch
        {
            JsonValueKind.Object => value.EnumerateObject().All(member => IsWithinDepth(member.Value, limit - 1)),
            JsonValueKind.Array => value.EnumerateArray().All(item => IsWithinDepth(item, limit - 1)),
            _ => true,
        };
    }

    private static string? Clean(string? text, int maxLength, bool hasLines = false)
    {
        if (text is null)
        {
            return null;
        }

        var clean = new StringBuilder();
        foreach (Rune rune in text.EnumerateRunes())
        {
            // The runes of text that is not well-formed are replacement characters.
            if ((IsDisplayable(rune) || (hasLines && rune.Value == '\n')) && clean.Length + rune.Utf16SequenceLength <= maxLength)
            {
                _ = clean.Append(rune);
            }
        }

        string result = clean.ToString().Trim();
        return result.Length == 0 ? null : result;
    }

    private static bool IsDisplayable(string text)
    {
        if (!IsWellFormed(text))
        {
            return false;
        }

        foreach (Rune rune in text.EnumerateRunes())
        {
            if (!IsDisplayable(rune))
            {
                return false;
            }
        }

        return true;
    }

    // Line ends and marks that turn the direction of the text around can make a list or a log show something else than what is there.
    private static bool IsDisplayable(Rune rune)
    {
        return Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            && rune.Value is not ((>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069));
    }
}
