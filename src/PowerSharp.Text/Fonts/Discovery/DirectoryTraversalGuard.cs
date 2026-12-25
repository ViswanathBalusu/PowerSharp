// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Diagnostics;

namespace PowerSharp.Text.Fonts.Discovery;

/// <summary>What a <see cref="DirectoryTraversalGuard"/> decides about a directory.</summary>
internal enum DirectoryAdmission
{
    /// <summary>Enter the directory.</summary>
    Enter = 0,

    /// <summary>The directory, reached through a link or not, was entered before, so entering it again would repeat or loop (FR-LYT-434).</summary>
    Cycle = 1,

    /// <summary>The directory is deeper than <c>Font.MaxDirectoryDepth</c> below the folder that discovery started in (FR-LYT-434).</summary>
    TooDeep = 2,
}

/// <summary>
/// The limits of one font discovery walk (FR-LYT-043, FR-LYT-434, spec 12 section 8.2): the nesting depth of directories, directory
/// cycles through links, the number of files that are examined and the size of each file. The walker asks the guard before it enters a
/// directory and before it reads a file; the guard never touches the contents of a file.
/// </summary>
/// <remarks>
/// <para>
/// A directory is identified by its real path: every link (a symbolic link, or a junction) in its path is replaced by its
/// target before it is compared, so a link back to an ancestor, a link to itself, a chain of links and a folder below a link are all recognized as the directory
/// they lead to. A directory is entered at most once per walk, which also keeps a directory that two links lead to from being scanned
/// twice. A link whose target cannot be resolved keeps its own path. The comparison ignores case on Windows and macOS.
/// </para>
/// <para>
/// A file beyond <c>Font.MaxFilesScanned</c> stops the walk with one PS1209 (<see cref="IsStopped"/>); a file larger than
/// <c>Font.MaxFileSize</c> is skipped with PS1201 and still counts as scanned. Neither fails anything else: discovery goes on with the
/// fonts it has. A directory that is skipped because of a cycle or its depth is skipped without a diagnostic, because chapter 12 names
/// no code for it. An instance is used by one walk on one thread.
/// </para>
/// </remarks>
internal sealed class DirectoryTraversalGuard
{
    // As many as Linux follows for one path.
    private const int MaxLinks = 40;

    private readonly DiagnosticsReporter _reporter;
    private readonly Func<string, string> _identify;
    private readonly HashSet<string> _entered;
    private int _filesScanned;

    /// <summary>Initializes a guard for one walk.</summary>
    /// <param name="reporter">The reporter that receives PS1201 and PS1209.</param>
    /// <param name="identify">
    /// Maps the path of a directory to its identity, normally the real path with links resolved; <see langword="null"/> uses
    /// <see cref="ResolveRealPath(string)"/>. Tests pass a fake file system here.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal DirectoryTraversalGuard(DiagnosticsReporter reporter, Func<string, string>? identify = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        _reporter = reporter;
        _identify = identify ?? ResolveRealPath;
        _entered = new HashSet<string>(SystemFontFolders.PathComparer);
    }

    /// <summary>Gets the number of files that the walk has examined (<see cref="TryAdmitFile"/> calls that were not refused for the count).</summary>
    internal int FilesScanned => _filesScanned;

    /// <summary>Gets a value indicating whether the walk has reached <c>Font.MaxFilesScanned</c> and must not read another file.</summary>
    internal bool IsStopped { get; private set; }

    /// <summary>Decides whether the walk may enter a directory, and remembers the directory when it may.</summary>
    /// <param name="path">The path of the directory, as the walk found it (a link is not resolved).</param>
    /// <param name="depth">The nesting depth of the directory: 0 for the folder that the walk started in, 1 for its subdirectories.</param>
    /// <returns>The decision; only <see cref="DirectoryAdmission.Enter"/> admits the directory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is negative.</exception>
    internal DirectoryAdmission Admit(string path, int depth)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        if (depth > TextLimits.MaxDirectoryDepth)
        {
            return DirectoryAdmission.TooDeep;
        }

        return _entered.Add(_identify(path)) ? DirectoryAdmission.Enter : DirectoryAdmission.Cycle;
    }

    /// <summary>
    /// Decides whether the walk may read a font file, and counts it. Reports PS1209 once when the walk reaches
    /// <c>Font.MaxFilesScanned</c> and PS1201 for a file that is larger than <c>Font.MaxFileSize</c> (FR-LYT-043).
    /// </summary>
    /// <param name="fileName">The name or path of the file, for diagnostics.</param>
    /// <param name="length">The length of the file in bytes.</param>
    /// <returns><see langword="true"/> when the file may be read; <see langword="false"/> when it is skipped.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> is <see langword="null"/>.</exception>
    internal bool TryAdmitFile(string fileName, long length)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (IsStopped)
        {
            return false;
        }

        if (_filesScanned >= TextLimits.MaxFilesScanned)
        {
            IsStopped = true;
            DiagnosticDescriptor stopped = DiagnosticDescriptors.FontDiscoveryStoppedAtFontMaxFilesScanned;
            if (_reporter.IsEnabled(stopped))
            {
                _reporter.Report(stopped, new DiagnosticLocation(PartName: fileName), deduplicationKey: "Font.MaxFilesScanned");
            }

            return false;
        }

        _filesScanned++;
        if (length > TextLimits.MaxFileSize)
        {
            DiagnosticDescriptor unusable = DiagnosticDescriptors.FontFileOrFaceUnusable;
            if (_reporter.IsEnabled(unusable))
            {
                const string Reason = "The font file is larger than Font.MaxFileSize (512 MiB).";
                _reporter.Report(unusable, new DiagnosticLocation(PartName: fileName), [new("reason", Reason)], deduplicationKey: "Font.MaxFileSize@" + fileName);
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves the real path of a directory or a file: its full path in which every link, also one above the directory, is replaced by its target. A relative target counts from the real path of the
    /// folder that holds the link, as in the file system. A link that cannot be resolved, or a directory that cannot be examined, keeps its own path.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The real path, without a trailing separator.</returns>
    internal static string ResolveRealPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int links = 0;
        return Resolve(Path.GetFullPath(path), ref links);
    }

    private static string Resolve(string full, ref int links)
    {
        full = Path.TrimEndingDirectorySeparator(full);
        if (Path.GetDirectoryName(full) is not { } parent)
        {
            return full;
        }

        string own = Path.Join(Resolve(parent, ref links), Path.GetFileName(full));
        string? target = null;
        try
        {
            target = new DirectoryInfo(own).LinkTarget;
            if (target is not null)
            {
                target = Path.GetFullPath(target, Path.GetDirectoryName(own)!);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // The link cannot be read: the directory keeps its own path.
            target = null;
        }

        // Links that lead in a circle end here.
        return target is null || ++links > MaxLinks ? own : Resolve(target, ref links);
    }
}
