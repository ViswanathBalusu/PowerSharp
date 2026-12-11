// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Primitives.Resources;

/// <summary>What <see cref="PathSafety.Check"/> found wrong with a path, if anything.</summary>
internal enum PathProblem
{
    /// <summary>Nothing: the text is a plain path.</summary>
    None,

    /// <summary>The text is empty.</summary>
    Empty,

    /// <summary>The text holds NUL or another control character (FR-DIA-263).</summary>
    ControlCharacter,

    /// <summary>The text is a device or extended path (<c>\\?\</c>, <c>\\.\</c>, <c>\??\</c>) or names a reserved device such as <c>CON</c> (FR-DIA-263).</summary>
    Device,

    /// <summary>The text names an alternate data stream: a colon other than the one of a drive letter (FR-DIA-263).</summary>
    AlternateDataStream,

    /// <summary>The text starts with two separators: a UNC path (FR-DIA-262).</summary>
    Unc,
}

/// <summary>The outcome of <see cref="PathSafety.ResolveLinks"/>.</summary>
internal enum LinkWalkStatus
{
    /// <summary>Every link on the path was followed; the result is the real path.</summary>
    Resolved,

    /// <summary>More links were followed than <see cref="PathSafety.MaxLinkHops"/>, which is a loop or an attack.</summary>
    TooManyLinks,

    /// <summary>A link points at a device, extended or UNC path, or at text that is not a path; it is not followed.</summary>
    UnsafeTarget,
}

/// <summary>
/// The text and file-system checks of the sandboxed file-system resolver (spec 05 section 6.9, FR-DIA-261 to FR-DIA-264). The text
/// checks are the same on every platform, so a document behaves alike wherever it is opened: a path that one platform would read as a
/// device or a stream is refused on all of them. The file-system checks (links, letter case) ask the file system and never branch on the
/// operating system.
/// </summary>
/// <remarks>
/// All members are thread-safe. The class never writes to the file system and never opens a file for reading; the link walk only reads
/// link targets and the case probe only lists one directory.
/// </remarks>
internal static class PathSafety
{
    /// <summary>The most links that one resolution follows, like the <c>MAXSYMLINKS</c> of common systems.</summary>
    public const int MaxLinkHops = 40;

    // The reserved device names of Windows file systems, which are refused on every platform (FR-DIA-263).
    private static readonly string[] s_deviceNames = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$"];

    /// <summary>Tells whether a character separates path segments for the checks: both <c>/</c> and <c>\</c>, on every platform.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a separator.</returns>
    public static bool IsSeparator(char c)
    {
        return c is '/' or '\\';
    }

    /// <summary>
    /// Checks the text of a path before it is combined or canonicalized, and again afterwards (spec 05 section 6.9 step 1).
    /// </summary>
    /// <param name="path">The path text, already percent-decoded.</param>
    /// <returns>The first problem found, in the order device, UNC, control character, alternate data stream; or <see cref="PathProblem.None"/>.</returns>
    public static PathProblem Check(ReadOnlySpan<char> path)
    {
        if (path.IsEmpty)
        {
            return PathProblem.Empty;
        }

        foreach (char c in path)
        {
            if (char.IsControl(c))
            {
                return PathProblem.ControlCharacter;
            }
        }

        if (IsDevicePrefix(path) || HasDeviceSegment(path))
        {
            return PathProblem.Device;
        }

        if (path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]))
        {
            return PathProblem.Unc;
        }

        int colon = path.IndexOf(':');
        while (colon >= 0)
        {
            // Only the colon of a drive letter at the start ("C:") is allowed.
            if (colon != 1 || !char.IsAsciiLetter(path[0]))
            {
                return PathProblem.AlternateDataStream;
            }

            int next = path[(colon + 1)..].IndexOf(':');
            colon = next < 0 ? -1 : colon + 1 + next;
        }

        return PathProblem.None;
    }

    /// <summary>Tells whether a segment names a reserved device such as <c>CON</c>, <c>NUL.txt</c> or <c>COM1</c>.</summary>
    /// <param name="segment">One path segment.</param>
    /// <returns><see langword="true"/> when the segment, without its extension and trailing spaces, is a reserved device name.</returns>
    public static bool IsReservedDeviceName(ReadOnlySpan<char> segment)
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

        if (name.Length == 4
            && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)))
        {
            // COM0 to COM9 and LPT0 to LPT9, and the superscript digits 1, 2 and 3.
            char last = name[3];
            return char.IsAsciiDigit(last) || last is '\u00B9' or '\u00B2' or '\u00B3';
        }

        return false;
    }

    /// <summary>
    /// Tests a full path against a root that ends with a separator, on a separator boundary (spec 05 section 6.9 step 3): <c>/data/a</c>
    /// is inside <c>/data/</c>, <c>/data2/a</c> is not.
    /// </summary>
    /// <param name="fullPath">The canonical full path.</param>
    /// <param name="root">The canonical root, ending with a separator.</param>
    /// <param name="ignoreCase">Whether the file system of the root ignores letter case.</param>
    /// <param name="rebased">
    /// The path with its root part spelled exactly as <paramref name="root"/>, so that a match without regard to case still opens a file
    /// below the root itself; <see langword="null"/> when the path is outside.
    /// </param>
    /// <returns><see langword="true"/> when the path lies below the root.</returns>
    public static bool TryRebase(string fullPath, string root, bool ignoreCase, out string? rebased)
    {
        if (fullPath.Length > root.Length && fullPath.StartsWith(root, StringComparison.Ordinal))
        {
            rebased = fullPath;
            return true;
        }

        if (ignoreCase && fullPath.Length > root.Length && fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            rebased = string.Concat(root, fullPath.AsSpan(root.Length));
            return true;
        }

        rebased = null;
        return false;
    }

    /// <summary>
    /// Splits the part of a canonical path after a prefix into its segments at the separators of the platform, dropping empty ones. (A
    /// backslash is part of a name where the platform does not separate with it.)
    /// </summary>
    /// <param name="path">The canonical path.</param>
    /// <param name="start">The index where the segments start.</param>
    /// <returns>The segments in order.</returns>
    public static List<string> Segments(string path, int start)
    {
        List<string> segments = [];
        int begin = start;
        for (int i = start; i <= path.Length; i++)
        {
            if (i == path.Length || path[i] == Path.DirectorySeparatorChar || path[i] == Path.AltDirectorySeparatorChar)
            {
                if (i > begin)
                {
                    segments.Add(path[begin..i]);
                }

                begin = i + 1;
            }
        }

        return segments;
    }

    /// <summary>
    /// Follows every symbolic link, junction and other name-surrogate reparse point on a path, one segment at a time, to the real path
    /// (spec 05 section 6.9 step 4). A link with a relative target is resolved against the directory that holds it, and the target is
    /// walked again from its own root, so a link inside the target is followed too.
    /// </summary>
    /// <param name="start">A directory that is known to hold no link, such as the real path of a root or the root of a volume.</param>
    /// <param name="segments">The segments below <paramref name="start"/>; the list is consumed.</param>
    /// <param name="allowUnc">Whether a link may point at a UNC path.</param>
    /// <param name="linkSeen">Set to <see langword="true"/> when at least one link was followed.</param>
    /// <param name="realPath">The real path when the status is <see cref="LinkWalkStatus.Resolved"/>, otherwise <see langword="null"/>.</param>
    /// <returns>The status of the walk.</returns>
    /// <exception cref="IOException">The file system failed while a link was read.</exception>
    /// <exception cref="UnauthorizedAccessException">A link could not be read.</exception>
    public static LinkWalkStatus ResolveLinks(string start, List<string> segments, bool allowUnc, out bool linkSeen, out string? realPath)
    {
        linkSeen = false;
        realPath = null;
        string current = start;
        int hops = 0;
        int index = 0;
        while (index < segments.Count)
        {
            string segment = segments[index++];
            string next = Path.Join(current, segment);
            string? target = new FileInfo(next).LinkTarget;
            if (target is null)
            {
                current = next;
                continue;
            }

            linkSeen = true;
            if (++hops > MaxLinkHops)
            {
                return LinkWalkStatus.TooManyLinks;
            }

            PathProblem problem = Check(target);
            if (problem is PathProblem.Empty or PathProblem.ControlCharacter or PathProblem.Device || (problem == PathProblem.Unc && !allowUnc))
            {
                return LinkWalkStatus.UnsafeTarget;
            }

            string resolved = Path.GetFullPath(target, current);
            PathProblem resolvedProblem = Check(resolved);
            if (resolvedProblem is PathProblem.ControlCharacter or PathProblem.Device or PathProblem.AlternateDataStream
                || (resolvedProblem == PathProblem.Unc && !allowUnc))
            {
                return LinkWalkStatus.UnsafeTarget;
            }

            string? root = Path.GetPathRoot(resolved);
            if (string.IsNullOrEmpty(root))
            {
                return LinkWalkStatus.UnsafeTarget;
            }

            // Walk the target again from its root, then the segments that were still to come.
            List<string> pending = Segments(resolved, root.Length);
            pending.AddRange(segments.GetRange(index, segments.Count - index));
            segments = pending;
            index = 0;
            current = root;
        }

        realPath = current;
        return LinkWalkStatus.Resolved;
    }

    /// <summary>
    /// Finds out whether the file system that holds a directory ignores letter case, by asking it (spec 05 section 6.9 step 3 says "the
    /// file system's case rules"; they differ between volumes of one machine, so no platform default would be right). The probe swaps the
    /// case of one letter of the deepest existing segment of the path that has a letter and looks whether the swapped name exists as the
    /// same entry.
    /// </summary>
    /// <param name="directory">The canonical full path of a directory.</param>
    /// <returns>
    /// <see langword="true"/> when the file system was seen to ignore case; <see langword="false"/> when it respects case or the probe
    /// could not tell, which is the safe answer because it only ever refuses more.
    /// </returns>
    public static bool ProbeIgnoresCase(string directory)
    {
        string current = Path.TrimEndingDirectorySeparator(directory);
        try
        {
            while (true)
            {
                string? parent = Path.GetDirectoryName(current);
                string name = Path.GetFileName(current);
                if (parent is null || name.Length == 0)
                {
                    return false;
                }

                string swapped = SwapFirstLetterCase(name);
                if (!ReferenceEquals(swapped, name) && Path.Exists(current) && swapped.IndexOfAny(['*', '?']) < 0)
                {
                    if (!Path.Exists(Path.Join(parent, swapped)))
                    {
                        return false;
                    }

                    // The swapped name exists: it is either the same entry (the file system ignores case, and the directory lists one
                    // entry of that name in any case) or a sibling that differs in case (the directory lists two).
                    var options = new EnumerationOptions
                    {
                        MatchCasing = MatchCasing.CaseInsensitive,
                        RecurseSubdirectories = false,
                        IgnoreInaccessible = true,
                        AttributesToSkip = 0,
                    };
                    int entries = 0;
                    foreach (string entry in Directory.EnumerateFileSystemEntries(parent, name, options))
                    {
                        if (string.Equals(Path.GetFileName(entry), name, StringComparison.OrdinalIgnoreCase))
                        {
                            entries++;
                        }
                    }

                    return entries == 1;
                }

                current = parent;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    private static string SwapFirstLetterCase(string name)
    {
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsAsciiLetter(c))
            {
                return string.Create(name.Length, (name, i), static (span, state) =>
                {
                    state.name.AsSpan().CopyTo(span);
                    char letter = span[state.i];
                    span[state.i] = char.IsAsciiLetterUpper(letter) ? (char)(letter | 0x20) : (char)(letter & ~0x20);
                });
            }
        }

        return name;
    }

    private static bool IsDevicePrefix(ReadOnlySpan<char> path)
    {
        // \\?\ and \\.\ (and their forward-slash spellings), and the NT object prefix \??\.
        if (path.Length >= 4 && IsSeparator(path[0]) && IsSeparator(path[1]) && path[2] is '?' or '.' && IsSeparator(path[3]))
        {
            return true;
        }

        return path.Length >= 4 && IsSeparator(path[0]) && path[1] == '?' && path[2] == '?' && IsSeparator(path[3]);
    }

    private static bool HasDeviceSegment(ReadOnlySpan<char> path)
    {
        int begin = 0;
        for (int i = 0; i <= path.Length; i++)
        {
            if (i == path.Length || IsSeparator(path[i]))
            {
                if (i > begin && IsReservedDeviceName(path[begin..i]))
                {
                    return true;
                }

                begin = i + 1;
            }
        }

        return false;
    }
}
