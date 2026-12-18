// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Checks the relative path of an export file (FR-PDF-008, spec 27 section 3.3). Every <see cref="IExportOutput"/> of the library calls it first;
/// an exporter or a custom output that builds its own paths can call it too.
/// </summary>
/// <remarks>
/// <para>
/// The rules are the same on every platform, so a deck that exports on Linux also unpacks on Windows. A path is refused when it is empty, takes
/// more than <see cref="MaxPathLength"/> UTF-16 code units, is rooted (starts with <c>/</c>), has an empty segment (<c>a//b</c>, or a trailing
/// <c>/</c>), has a segment of only dots (<c>.</c>, <c>..</c>, <c>...</c>), or holds a backslash, a colon, NUL or another control character,
/// or a lone surrogate (FR-PDF-008).
/// </para>
/// <para>
/// Three rules go beyond FR-PDF-008 and exist because a file system of the Windows family would otherwise read the name differently from the
/// text: a segment must not end in a dot or a space, must not contain <c>&lt; &gt; " | ? *</c>, and must not be a reserved device name
/// (<c>CON</c>, <c>PRN</c>, <c>AUX</c>, <c>NUL</c>, <c>COM0</c> to <c>COM9</c>, <c>LPT0</c> to <c>LPT9</c>, <c>CONIN$</c>, <c>CONOUT$</c>, with
/// or without an extension).
/// </para>
/// </remarks>
public static class ExportPathValidator
{
    /// <summary>The longest path that is accepted, in UTF-16 code units: 260 (FR-PDF-008).</summary>
    public const int MaxPathLength = 260;

    private static readonly string[] s_deviceNames = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"];

    /// <summary>Checks a path and throws when it is not acceptable.</summary>
    /// <param name="relativePath">The path to check.</param>
    /// <param name="paramName">The name of the parameter that the exception reports.</param>
    /// <exception cref="ArgumentNullException"><paramref name="relativePath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks a rule; the message names the rule and does not repeat the path.</exception>
    public static void Validate(string relativePath, string paramName = "relativePath")
    {
        ArgumentNullException.ThrowIfNull(relativePath, paramName);
        if (!TryValidate(relativePath, out string? problem))
        {
            throw new ArgumentException(problem, paramName);
        }
    }

    /// <summary>Checks a path.</summary>
    /// <param name="relativePath">The path to check.</param>
    /// <param name="problem">The rule that the path breaks, or <see langword="null"/> when it is acceptable.</param>
    /// <returns><see langword="true"/> when the path is acceptable.</returns>
    public static bool TryValidate([NotNullWhen(true)] string? relativePath, [NotNullWhen(false)] out string? problem)
    {
        if (relativePath is null)
        {
            problem = "The path is null.";
            return false;
        }

        problem = Find(relativePath);
        return problem is null;
    }

    private static string? Find(string path)
    {
        if (path.Length == 0)
        {
            return "The path is empty.";
        }

        if (path.Length > MaxPathLength)
        {
            return "The path takes more than 260 UTF-16 code units.";
        }

        for (int i = 0; i < path.Length; i++)
        {
            char c = path[i];
            if (char.IsControl(c))
            {
                return "The path contains NUL or another control character.";
            }

            if (c == '\\')
            {
                return "The path contains a backslash; separate segments with a forward slash.";
            }

            if (c == ':')
            {
                return "The path contains a colon.";
            }

            if (c is '<' or '>' or '"' or '|' or '?' or '*')
            {
                return "The path contains a character that file systems of the Windows family do not allow in a name (< > \" | ? *).";
            }

            if (char.IsHighSurrogate(c) && i + 1 < path.Length && char.IsLowSurrogate(path[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                return "The path contains a lone surrogate, so it is not well-formed UTF-16.";
            }
        }

        if (path[0] == '/')
        {
            return "The path is rooted; it must be relative to the root of the output.";
        }

        int begin = 0;
        for (int i = 0; i <= path.Length; i++)
        {
            if (i < path.Length && path[i] != '/')
            {
                continue;
            }

            string? segmentProblem = FindInSegment(path.AsSpan(begin, i - begin));
            if (segmentProblem is not null)
            {
                return segmentProblem;
            }

            begin = i + 1;
        }

        return null;
    }

    private static string? FindInSegment(ReadOnlySpan<char> segment)
    {
        if (segment.IsEmpty)
        {
            return "The path has an empty segment (a doubled or trailing slash).";
        }

        if (segment.IndexOfAnyExcept('.') < 0)
        {
            return "The path has a segment of only dots (., .. or longer).";
        }

        if (segment[^1] is '.' or ' ')
        {
            return "A segment of the path ends in a dot or a space, which file systems of the Windows family drop.";
        }

        if (IsReservedDeviceName(segment))
        {
            return "A segment of the path is a reserved device name such as CON, NUL, COM1 or LPT1.";
        }

        return null;
    }

    private static bool IsReservedDeviceName(ReadOnlySpan<char> segment)
    {
        int dot = segment.IndexOf('.');
        ReadOnlySpan<char> name = (dot < 0 ? segment : segment[..dot]).TrimEnd(' ');
        foreach (string device in s_deviceNames)
        {
            if (name.Equals(device, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        // COM0 to COM9 and LPT0 to LPT9, and the same with the superscript digits 1, 2 and 3.
        return name.Length == 4
            && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
            && (char.IsAsciiDigit(name[3]) || name[3] is '\u00B9' or '\u00B2' or '\u00B3');
    }
}
