// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>
/// The directories in which the server may read and write (spec 39 section 7.3, FR-AIS-115, FR-AIS-130). The decision is that of the sandboxed resolver of
/// spec 05 section 6.9, for writing too: it checks the text of the path, follows every link and compares the end with the roots.
/// </summary>
/// <remarks>The messages never contain a path of the machine. A program that changes links below a root while a call runs is not covered (spec 39 section 10, question 8).</remarks>
internal sealed class PathSandbox
{
    private const string Denied = "PSA0503";
    private const string NotFound = "PSA0504";

    private readonly string? _base;
    private readonly IResourceResolver? _resolver;

    internal PathSandbox(IReadOnlyList<string> roots)
    {
        if (roots.Count > 0)
        {
            _base = Path.GetFullPath(roots[0]);
            _resolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([.. roots]) { MaxBytes = long.MaxValue });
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
        const string Hint = "Use a path below a directory that the operator allowed, such as deck.pptx.";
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
