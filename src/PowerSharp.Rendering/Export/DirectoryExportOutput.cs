// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Writes the files of an export into a directory (spec 27 section 3.3, FR-PDF-008). A file lands only below the root: the path is checked by
/// <see cref="ExportPathValidator"/>, then every link on the way (symbolic links, junctions) is resolved by hand, one segment at a time, and a
/// path whose real location is outside the real root is refused.
/// </summary>
/// <remarks>
/// <para>
/// The root and the folders below it are created when the first file needs them. An existing file is not replaced unless the output was
/// constructed with <c>overwrite: true</c>: without it the file is created with <see cref="FileMode.CreateNew"/>, which also refuses a link
/// that someone left at the path in the meantime. A link inside the root that leads to another place inside the root is followed; one that leads out, loops, is followed more than 40 times
/// or has a target that is not a usable path is refused with <see cref="IOException"/>. The file is opened at the resolved real path, not at the text
/// that the caller gave.
/// </para>
/// <para>
/// The check and the open are two steps. A process that can change the directory tree between them can still swap a folder for a link; the
/// output does not claim to defend against a concurrent local attacker, only against paths in the data that is exported.
/// </para>
/// </remarks>
public sealed class DirectoryExportOutput : IExportOutput
{
    /// <summary>The most links that one resolution follows, like the <c>MAXSYMLINKS</c> of common systems.</summary>
    private const int MaxLinkHops = 40;

    private const int BufferSize = 4096;

    // The volumes of Windows and macOS ignore the case of names by default; a comparison that did not would call "C:\Root\a" outside "c:\root".
    private static readonly StringComparison s_pathComparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private readonly string _root;
    private readonly bool _overwrite;

    /// <summary>Initializes an output that writes below a directory.</summary>
    /// <param name="root">The directory that receives the files; a relative path is taken from the current directory. It need not exist yet.</param>
    /// <param name="overwrite"><see langword="true"/> to replace existing files; <see langword="false"/> (the default) to refuse them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is empty or white space, or is not a valid path.</exception>
    public DirectoryExportOutput(string root, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _overwrite = overwrite;
    }

    /// <inheritdoc/>
    /// <exception cref="UnauthorizedAccessException">The file system denies the write.</exception>
    public Stream CreateFile(string relativePath, string contentType)
    {
        ExportPathValidator.Validate(relativePath);
        ArgumentNullException.ThrowIfNull(contentType);

        string realRoot = PrepareRoot();
        string target = ResolveTarget(realRoot, relativePath);
        if (Directory.Exists(target))
        {
            throw new IOException("A directory exists where the export file would be written.");
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        return new FileStream(
            target,
            _overwrite ? FileMode.Create : FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read,
            BufferSize,
            FileOptions.Asynchronous);
    }

    /// <inheritdoc/>
    /// <remarks>A directory at the path counts as existing, because it would stop the file from being created.</remarks>
    public bool Exists(string relativePath)
    {
        ExportPathValidator.Validate(relativePath);
        if (!Directory.Exists(_root))
        {
            return false;
        }

        string? realRoot = ResolveRealPath(_root);
        if (realRoot is null)
        {
            throw new IOException("The root of the export output cannot be resolved safely (a loop of links, or a link that is not usable).");
        }

        return Path.Exists(ResolveTarget(realRoot, relativePath));
    }

    /// <summary>Creates the root when it is missing and returns its real path, with every link resolved.</summary>
    private string PrepareRoot()
    {
        if (!Directory.Exists(_root))
        {
            if (File.Exists(_root))
            {
                throw new IOException("The root of the export output is a file.");
            }

            _ = Directory.CreateDirectory(_root);
        }

        return ResolveRealPath(_root) ?? throw new IOException("The root of the export output cannot be resolved safely (a loop of links, or a link that is not usable).");
    }

    /// <summary>Builds the real path of a validated relative path and refuses one that is not below the real root.</summary>
    private static string ResolveTarget(string realRoot, string relativePath)
    {
        string candidate = Path.Join(realRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        string? real = ResolveRealPath(candidate);
        if (real is null)
        {
            throw new IOException("The export path cannot be resolved safely (a loop of links, too many links, or a link that is not usable).");
        }

        string prefix = Path.EndsInDirectorySeparator(realRoot) ? realRoot : realRoot + Path.DirectorySeparatorChar;
        if (real.Length <= prefix.Length || !real.StartsWith(prefix, s_pathComparison))
        {
            throw new IOException("The export path resolves to a place outside the root of the export output.");
        }

        return real;
    }

    /// <summary>
    /// Follows every symbolic link, junction and other link on an absolute path, one segment at a time, to the real path. A link with a
    /// relative target is resolved against the directory that holds it, and the target is walked again from its own root, so a link on the
    /// path of the target is followed too. A segment that does not exist is kept as it is.
    /// </summary>
    /// <param name="fullPath">An absolute path in its canonical form, without <c>.</c> or <c>..</c> segments.</param>
    /// <returns>The real path, or <see langword="null"/> when more than <see cref="MaxLinkHops"/> links were followed or a link has an unusable target.</returns>
    private static string? ResolveRealPath(string fullPath)
    {
        string current = Path.GetPathRoot(fullPath) ?? string.Empty;
        List<string> pending = Split(fullPath, current.Length);
        int index = 0;
        int hops = 0;
        while (index < pending.Count)
        {
            string next = Path.Join(current, pending[index++]);
            string? linkTarget = new FileInfo(next).LinkTarget;
            if (linkTarget is null)
            {
                current = next;
                continue;
            }

            if (++hops > MaxLinkHops)
            {
                return null;
            }

            string resolved;
            try
            {
                resolved = Path.GetFullPath(linkTarget, current);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }

            string resolvedRoot = Path.GetPathRoot(resolved) ?? string.Empty;
            List<string> rebuilt = Split(resolved, resolvedRoot.Length);
            rebuilt.AddRange(pending.GetRange(index, pending.Count - index));
            pending = rebuilt;
            index = 0;
            current = resolvedRoot;
        }

        return current;
    }

    private static List<string> Split(string path, int start)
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
}
