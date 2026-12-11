// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Vba;

/// <summary>
/// Parsing of the identifier strings of VBA references: the LibidReference of an Automation type library
/// ([MS-OVBA] 2.1.1.8) and the ProjectReference of another VBA project (2.1.1.12). FR-VBA-083.
/// </summary>
internal static class VbaLibId
{
    private const int GuidLength = 38;
    private const int MaxRegNameLength = 255;

    /// <summary>
    /// Parses a LibidReference: <c>*\G{guid}#major.minor#lcid#path#name</c>, with the kind letter G (Windows path)
    /// or H (Macintosh path) and the numbers in hexadecimal.
    /// </summary>
    /// <param name="libId">The identifier.</param>
    /// <param name="majorVersion">The major version of the type library.</param>
    /// <param name="minorVersion">The minor version of the type library.</param>
    /// <param name="lcid">The locale identifier of the type library.</param>
    /// <returns><see langword="true"/> when <paramref name="libId"/> follows the grammar.</returns>
    internal static bool TryParseLibidReference(string libId, out uint majorVersion, out uint minorVersion, out uint lcid)
    {
        majorVersion = 0;
        minorVersion = 0;
        lcid = 0;

        ReadOnlySpan<char> rest = libId;
        if (rest.Length < 3 + GuidLength || rest[0] != '*' || rest[1] != '\\' || (rest[2] != 'G' && rest[2] != 'H'))
        {
            return false;
        }

        if (!IsGuid(rest.Slice(3, GuidLength)))
        {
            return false;
        }

        rest = rest[(3 + GuidLength)..];
        if (!TryTake(ref rest, '#', out ReadOnlySpan<char> leading) || leading.Length != 0)
        {
            return false;
        }

        if (!TryTake(ref rest, '.', out ReadOnlySpan<char> major) || !TryParseHex(major, 4, out majorVersion))
        {
            return false;
        }

        if (!TryTake(ref rest, '#', out ReadOnlySpan<char> minor) || !TryParseHex(minor, 4, out minorVersion))
        {
            return false;
        }

        if (!TryTake(ref rest, '#', out ReadOnlySpan<char> lcidText) || !TryParseHex(lcidText, 8, out lcid))
        {
            return false;
        }

        // LibidPath may contain neither '#' nor '"' and no NUL; the name is the rest, up to 255 characters.
        if (!TryTake(ref rest, '#', out ReadOnlySpan<char> path) || path.IndexOfAny('"', '\0') >= 0)
        {
            return false;
        }

        return rest.Length <= MaxRegNameLength && rest.IndexOf('\0') < 0;
    }

    /// <summary>
    /// Checks a ProjectReference: <c>*\</c>, a kind letter from A to D and a path of characters other than NUL.
    /// </summary>
    /// <param name="projectReference">The identifier.</param>
    /// <returns><see langword="true"/> when <paramref name="projectReference"/> follows the grammar.</returns>
    internal static bool IsProjectReference(string projectReference)
    {
        return projectReference.Length >= 3
            && projectReference[0] == '*'
            && projectReference[1] == '\\'
            && projectReference[2] is >= 'A' and <= 'D'
            && projectReference.AsSpan(3).IndexOf('\0') < 0;
    }

    private static bool IsGuid(ReadOnlySpan<char> text)
    {
        if (text.Length != GuidLength || text[0] != '{' || text[^1] != '}')
        {
            return false;
        }

        for (int i = 1; i < GuidLength - 1; i++)
        {
            bool dash = i is 9 or 14 or 19 or 24;
            if (dash ? text[i] != '-' : !char.IsAsciiHexDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryTake(ref ReadOnlySpan<char> rest, char separator, out ReadOnlySpan<char> head)
    {
        int index = rest.IndexOf(separator);
        if (index < 0)
        {
            head = default;
            return false;
        }

        head = rest[..index];
        rest = rest[(index + 1)..];
        return true;
    }

    private static bool TryParseHex(ReadOnlySpan<char> text, int maxDigits, out uint value)
    {
        value = 0;
        if (text.Length == 0 || text.Length > maxDigits)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }
}
