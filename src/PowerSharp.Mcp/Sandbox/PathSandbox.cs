// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>
/// The directories in which the server may read and write (spec 39 section 7.3, FR-AIS-115, FR-AIS-130). The decision is that of the sandboxed resolver of
/// spec 05 section 6.9, for writing too: it checks the text of the path, follows every link and compares the end with the roots.
/// </summary>
/// <remarks>
/// The messages never contain a path of the machine. The path of a file is checked again when the file is open, so a program that changes links below a root
/// while a call runs leads nobody out. macOS does not tell that path; there the text is checked a second time, which leaves a short gap (spec 39 section 10,
/// question 8).
/// </remarks>
internal sealed class PathSandbox
{
    /// <summary>The code of a path without a file.</summary>
    internal const string NotFound = "PSA0504";

    private const string Denied = "PSA0503";

    private const string Hint = "Use a path below a directory that the operator allowed, such as deck.pptx.";

    private readonly string[] _roots;
    private readonly string? _base;
    private readonly IResourceResolver? _resolver;

    internal PathSandbox(IReadOnlyList<string> roots)
    {
        _roots = [.. roots.Select(Path.GetFullPath)];
        if (roots.Count > 0)
        {
            _base = _roots[0];
            _resolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([.. roots]) { MaxBytes = long.MaxValue });
        }
    }

    /// <summary>Gets what a test does between the check of a path and the use of it.</summary>
    internal Action? Checked { get; init; }

    /// <summary>Opens a file for reading, and makes sure that it is an ordinary file below a root.</summary>
    /// <exception cref="ToolFailureException">The path or the open file is outside the directories, or there is no such file.</exception>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be read.</exception>
    internal async ValueTask<FileStream> OpenInputAsync(string path, CancellationToken cancellationToken)
    {
        string full = await ResolveInputAsync(path, cancellationToken).ConfigureAwait(false);
        Checked?.Invoke();
        if (!OpenedFile.IsRegular(full))
        {
            throw Failure(Denied, "The path is no ordinary file.", Hint);
        }

        var file = new FileStream(full, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
        try
        {
            string? real = OpenedFile.PathOf(file.SafeFileHandle);
            if (!file.CanSeek || (real is not null && !IsBelowRoot(real)))
            {
                throw Failure(Denied, "The path is outside the allowed directories, or it is no ordinary file.", Hint);
            }

            if (real is null)
            {
                _ = await ResolveInputAsync(path, cancellationToken).ConfigureAwait(false);
            }

            return file;
        }
        catch
        {
            await file.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Makes a file that takes its place when it is complete. The directory is checked again, because an approval can take minutes.</summary>
    /// <exception cref="ToolFailureException">The directory is outside the allowed ones by now, or it is gone.</exception>
    /// <exception cref="IOException">The file cannot be made.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory must not be written.</exception>
    internal async ValueTask<OutputFile> CreateOutputAsync(string path, CancellationToken cancellationToken)
    {
        (string full, _) = await ResolveOutputAsync(path, cancellationToken).ConfigureAwait(false);
        Checked?.Invoke();
        string temporary = Path.Join(Path.GetDirectoryName(full), "." + RandomNumberGenerator.GetHexString(24, lowercase: true) + ".tmp");
        var file = new FileStream(temporary, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Options = FileOptions.Asynchronous });
        try
        {
            if (OpenedFile.PathOf(file.SafeFileHandle) is { } real)
            {
                // From here on the file goes by its real path, also when it has to be deleted.
                temporary = real;
                if (!IsBelowRoot(real))
                {
                    throw Failure(Denied, "The path is outside the allowed directories.", Hint);
                }
            }

            string target = Path.Join(Path.GetDirectoryName(temporary), Path.GetFileName(full));
            return new OutputFile(file, temporary, target, async stop => _ = await ResolveOutputAsync(path, stop).ConfigureAwait(false));
        }
        catch
        {
            await file.DisposeAsync().ConfigureAwait(false);
            OutputFile.Delete(temporary);
            throw;
        }
    }

    /// <summary>Finds a file to read.</summary>
    /// <exception cref="ToolFailureException">The path leads out of the directories, or there is no file.</exception>
    internal async ValueTask<string> ResolveInputAsync(string path, CancellationToken cancellationToken)
    {
        (string full, bool exists) = await ResolveAsync(path, cancellationToken).ConfigureAwait(false);
        return exists ? full : throw Failure(NotFound, "There is no such file.", "Check the path. It is relative to the directory of the server.");
    }

    /// <summary>Finds a place to write.</summary>
    /// <returns>The path, and whether a file is there already.</returns>
    /// <exception cref="ToolFailureException">The path leads out of the directories, or its directory does not exist.</exception>
    internal async ValueTask<(string Path, bool Exists)> ResolveOutputAsync(string path, CancellationToken cancellationToken)
    {
        (string full, bool exists) = await ResolveAsync(path, cancellationToken).ConfigureAwait(false);
        return exists || Directory.Exists(Path.GetDirectoryName(full))
            ? (full, exists)
            : throw Failure(NotFound, "The directory does not exist.", "Save into a directory that exists.");
    }

    // Both paths come from the system, which writes the same directory the same way, so the comparison is exact.
    private bool IsBelowRoot(string real)
    {
        return _roots.Any(root => OpenedFile.PathOfDirectory(root) is { } allowed
            && real.StartsWith(Path.EndsInDirectorySeparator(allowed) ? allowed : allowed + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    // Uri has rules of its own for reading a path, which take the text %41 for the letter A. So the URI is written here, with every character escaped.
    private static Uri? ToUri(string full)
    {
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || full.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        string[] segments = full.Split(Path.DirectorySeparatorChar);
        for (int i = 0; i < segments.Length; i++)
        {
            // The drive stays as it is.
            if (i > 0 || segments[i] is not [_, ':'])
            {
                segments[i] = Uri.EscapeDataString(segments[i]);
            }
        }

        string path = string.Join('/', segments);
        return Uri.TryCreate("file://" + (path.StartsWith('/') ? path : "/" + path), UriKind.Absolute, out Uri? uri) && uri.IsFile && !uri.IsUnc ? uri : null;
    }

    private static ToolFailureException Failure(string code, string detail, string hint)
    {
        return new ToolFailureException(ToolError.Of(code, detail) with { Pointer = "/path", Hint = hint });
    }

    private async ValueTask<(string Path, bool Exists)> ResolveAsync(string path, CancellationToken cancellationToken)
    {
        if (_resolver is null)
        {
            throw Failure(Denied, "The server has no directory for files.", "Ask the operator to allow a directory.");
        }

        string full;
        Uri? uri;
        try
        {
            full = Path.GetFullPath(path, _base!);

            // The resolver reads the path back out of the URI. When that is not the same text, the check would be about another file.
            uri = ToUri(full);
            if (uri is null || !string.Equals(uri.LocalPath, full, StringComparison.Ordinal))
            {
                throw Failure(Denied, "The path is not a plain path of a file.", Hint);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            throw Failure(Denied, "The path is not valid.", Hint);
        }

        ResourceResolution resolution = await _resolver.ResolveAsync(
            new ResourceRequest(ResourceKind.Other, ResourcePurpose.Import, uri.AbsoluteUri, uri, null, null, null, null, [], long.MaxValue), cancellationToken).ConfigureAwait(false);
        return resolution switch
        {
            ResourceResolution.Provided => (full, true),

            // A file that is there but cannot be read is no free place to write to.
            ResourceResolution.NotFound when !Path.Exists(full) => (full, false),
            ResourceResolution.Denied denied => throw Failure(Denied, denied.Reason, Hint),
            _ => throw Failure(Denied, "The file cannot be used.", Hint),
        };
    }
}
