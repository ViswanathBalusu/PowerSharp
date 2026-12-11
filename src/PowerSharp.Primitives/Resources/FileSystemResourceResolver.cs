// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The sandboxed file-system resolver (spec 05 section 6.9, FR-DIA-261 to FR-DIA-265): it serves <c>file:</c> URIs and relative targets
/// from below a set of allowed roots and denies everything that could leave them.
/// </summary>
/// <remarks>
/// <para>
/// For a request it runs the checks of spec 05 section 6.9 in order: the text of the path (UNC, device and extended paths, alternate data
/// streams, control characters, reserved device names), canonicalization with <see cref="Path.GetFullPath(string)"/>, the root check on
/// a separator boundary with the case rules of the root's file system, the walk that follows every link to the final target, and the
/// checks of the file itself (no directory, no device, the length). Requests in other schemes get
/// <see cref="ResourceResolution.UseDefault"/>, so the resolver can be part of a chain.
/// </para>
/// <para>
/// The reasons of the answers never contain a path, so diagnostics built from them disclose nothing about the file system
/// (FR-DIA-267). An empty file is served without being opened, which also keeps the resolver from opening a device or a pipe that the
/// file system reports with a length of zero. The content opens the file read-only with <see cref="FileShare.Read"/> and
/// <see cref="FileOptions.SequentialScan"/> when it is read, and checks the length of the open file again.
/// </para>
/// <para>
/// The checks and the open are separate system calls, so a process that can change the directories below a root while a request runs
/// can swap a checked file for a link in between; the sandbox protects against what documents say, not against concurrent writers
/// inside the roots. Hard links cannot be told from files and are served like them.
/// </para>
/// <para>The resolver is immutable and thread-safe.</para>
/// </remarks>
internal sealed class FileSystemResourceResolver : IResourceResolver
{
    private const string FileScheme = "file";

    private static readonly ResourceResolution s_useDefault = new ResourceResolution.UseDefault();

    private readonly Root[] _roots;
    private readonly bool _allowUnc;
    private readonly bool _allowLinks;
    private readonly long _maxBytes;

    /// <summary>Initializes the resolver: validates the options, canonicalizes the roots and probes their case rules.</summary>
    /// <param name="options">The sandbox.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are invalid (<see cref="FileSystemResolverOptions.Validate"/>).</exception>
    public FileSystemResourceResolver(FileSystemResolverOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        _allowUnc = options.AllowUncPaths;
        _allowLinks = options.AllowLinksInsideRoots;
        _maxBytes = options.MaxBytes;
        _roots = new Root[options.AllowedRoots.Count];
        for (int i = 0; i < _roots.Length; i++)
        {
            _roots[i] = Root.Create(options.AllowedRoots[i], _allowUnc);
        }
    }

    /// <inheritdoc />
    public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<ResourceResolution>(Resolve(request));
    }

    private static ResourceResolution.Denied Deny(string reason)
    {
        return new ResourceResolution.Denied(reason);
    }

    private static ResourceResolution.Denied DenyText(PathProblem problem)
    {
        return problem switch
        {
            PathProblem.Unc => Deny("UNC paths are not allowed."),
            PathProblem.Device => Deny("Device paths are not allowed."),
            PathProblem.AlternateDataStream => Deny("Alternate data streams are not allowed."),
            PathProblem.ControlCharacter => Deny("The path contains a control character."),
            _ => Deny("The path is empty."),
        };
    }

    private static ValueTask<Stream> Open(string path, long maxBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stream = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read,
                Options = FileOptions.SequentialScan,
            });
        try
        {
            if (!stream.CanSeek || stream.Length > maxBytes)
            {
                throw new IOException("The file is not a regular file, or it grew beyond the byte limit after it was checked.");
            }
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        return new ValueTask<Stream>(stream);
    }

    private ResourceResolution Resolve(ResourceRequest request)
    {
        // Step 1 of spec 05 section 6.9: the text of the path.
        string? path;
        bool unc;
        if (request.ResolvedUri is { } uri)
        {
            if (!uri.IsAbsoluteUri || !string.Equals(uri.Scheme, FileScheme, StringComparison.OrdinalIgnoreCase))
            {
                return s_useDefault;
            }

            if (!TryGetFilePath(uri, out path, out unc))
            {
                return Deny("The file URI is not valid.");
            }
        }
        else
        {
            if (!TryGetRelativePath(request.Target, out path, out unc))
            {
                return s_useDefault;
            }
        }

        if (unc && !_allowUnc)
        {
            return DenyText(PathProblem.Unc);
        }

        PathProblem problem = PathSafety.Check(path);
        if (problem == PathProblem.Unc && _allowUnc)
        {
            problem = PathProblem.None;
        }

        if (problem != PathProblem.None)
        {
            return DenyText(problem);
        }

        try
        {
            return ResolvePath(path, unc);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return Deny("The path is not valid.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new ResourceResolution.NotFound("The file cannot be read.");
        }
    }

    private ResourceResolution ResolvePath(string path, bool unc)
    {
        // Step 2: combine with the base directory and canonicalize.
        string full;
        if (unc || Path.IsPathRooted(path))
        {
            if (!Path.IsPathFullyQualified(path))
            {
                return Deny("The path is not an absolute path on this platform.");
            }

            full = Path.GetFullPath(path);
        }
        else
        {
            full = Path.GetFullPath(Path.Join(_roots[0].Given, path));
        }

        PathProblem problem = PathSafety.Check(full);
        if (problem == PathProblem.Unc && _allowUnc && unc)
        {
            problem = PathProblem.None;
        }

        if (problem != PathProblem.None)
        {
            return DenyText(problem);
        }

        if (unc && !(full.Length >= 2 && PathSafety.IsSeparator(full[0]) && PathSafety.IsSeparator(full[1])))
        {
            return Deny("UNC paths are not supported on this platform.");
        }

        // Step 3: the root check, on a separator boundary and with the root's case rules.
        if (!TryMatchRoot(full, out Root? root, out string? remainderPath, out int rootLength))
        {
            return Deny("The path is outside the allowed roots.");
        }

        // Step 4: follow every link below the root to the final target.
        List<string> segments = PathSafety.Segments(remainderPath!, rootLength);
        LinkWalkStatus status = PathSafety.ResolveLinks(root!.Real, segments, _allowUnc, out bool linkSeen, out string? realPath);
        if (status == LinkWalkStatus.TooManyLinks)
        {
            return Deny("The path passes through too many links.");
        }

        if (status == LinkWalkStatus.UnsafeTarget)
        {
            return Deny("A link on the path points at a device, a stream or a remote location.");
        }

        if (linkSeen && !_allowLinks)
        {
            return Deny("The path passes through a link.");
        }

        if (!TryMatchReal(realPath!, out string? final))
        {
            return Deny("A link on the path leads outside the allowed roots.");
        }

        // Step 5: the file itself.
        if (Directory.Exists(final))
        {
            return Deny("The path is a directory.");
        }

        var info = new FileInfo(final!);
        if (!info.Exists)
        {
            return new ResourceResolution.NotFound("The file does not exist.");
        }

        long length = info.Length;
        if (length > _maxBytes)
        {
            return Deny("The file is larger than the byte limit of the resolver.");
        }

        if (length == 0)
        {
            return new ResourceResolution.Provided(ResourceContent.FromBytes(ReadOnlyMemory<byte>.Empty, null));
        }

        long maxBytes = _maxBytes;
        string target = final!;
        return new ResourceResolution.Provided(new ResourceContent(token => Open(target, maxBytes, token), length, null));
    }

    // The canonical path against the roots, as given or as resolved; the remainder is rebased onto the real path of the root.
    private bool TryMatchRoot(string full, out Root? match, out string? rebased, out int rootLength)
    {
        foreach (Root root in _roots)
        {
            if (PathSafety.TryRebase(full, root.Given, root.IgnoreCase, out string? viaGiven))
            {
                match = root;
                rebased = viaGiven;
                rootLength = root.Given.Length;
                return true;
            }

            if (PathSafety.TryRebase(full, root.Real, root.IgnoreCase, out string? viaReal))
            {
                match = root;
                rebased = viaReal;
                rootLength = root.Real.Length;
                return true;
            }
        }

        match = null;
        rebased = null;
        rootLength = 0;
        return false;
    }

    // The real path after the link walk must lie below the real path of a root.
    private bool TryMatchReal(string realPath, out string? rebased)
    {
        foreach (Root root in _roots)
        {
            if (PathSafety.TryRebase(realPath, root.Real, root.IgnoreCase, out rebased))
            {
                return true;
            }
        }

        rebased = null;
        return false;
    }

    // file:///C:/dir/a.png, file:///home/a.png, file://localhost/..., file://server/share/a.png.
    private static bool TryGetFilePath(Uri uri, [NotNullWhen(true)] out string? path, out bool unc)
    {
        path = null;
        unc = false;
        string decoded = Uri.UnescapeDataString(uri.AbsolutePath);
        string host = uri.Host;
        if (host.Length > 0 && !string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            unc = true;
            path = "//" + host + decoded;
            return true;
        }

        // "/C:/dir" is the drive-letter form of RFC 8089 appendix E.2.
        if (decoded.Length >= 3 && decoded[0] == '/' && char.IsAsciiLetter(decoded[1]) && decoded[2] == ':'
            && (decoded.Length == 3 || PathSafety.IsSeparator(decoded[3])))
        {
            decoded = decoded[1..];
        }

        path = decoded;
        unc = decoded.Length >= 2 && PathSafety.IsSeparator(decoded[0]) && PathSafety.IsSeparator(decoded[1]);
        return decoded.Length > 0;
    }

    // A relative reference without a base: its path, percent-decoded, without query and fragment; a target with a scheme is not ours.
    private static bool TryGetRelativePath(string target, [NotNullWhen(true)] out string? path, out bool unc)
    {
        path = null;
        unc = false;
        string text = target.Trim(' ', '\t', '\r', '\n', '\f');
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (PathSafety.IsSeparator(c) || c is '?' or '#')
            {
                break;
            }

            if (c == ':')
            {
                // A colon after a scheme name (RFC 3986 section 3.1) makes an absolute URI, which is not ours. Anything else (a drive
                // letter, an escaped device prefix, a stream name) stays a path, and the checks below confine or deny it.
                if (IsSchemeName(text.AsSpan(0, i)))
                {
                    return false;
                }

                break;
            }
        }

        int end = text.IndexOfAny(['?', '#']);
        if (end >= 0)
        {
            text = text[..end];
        }

        if (text.Length == 0)
        {
            return false;
        }

        path = Uri.UnescapeDataString(text);
        unc = path.Length >= 2 && PathSafety.IsSeparator(path[0]) && PathSafety.IsSeparator(path[1]);
        return true;
    }

    // scheme = ALPHA *( ALPHA / DIGIT / "+" / "-" / "." ); one letter is a drive letter, not a scheme.
    private static bool IsSchemeName(ReadOnlySpan<char> text)
    {
        if (text.Length < 2 || !char.IsAsciiLetter(text[0]))
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>An allowed root, canonicalized once: as given, as resolved through its links, and with the case rules of its file system.</summary>
    private sealed class Root
    {
        private Root(string given, string real, bool ignoreCase)
        {
            Given = given;
            Real = real;
            IgnoreCase = ignoreCase;
        }

        /// <summary>Gets the canonical path as given, ending with a separator.</summary>
        public string Given { get; }

        /// <summary>Gets the canonical path with its links resolved, ending with a separator; the same as <see cref="Given"/> without links.</summary>
        public string Real { get; }

        /// <summary>Gets a value that tells whether the file system of the root ignores letter case.</summary>
        public bool IgnoreCase { get; }

        public static Root Create(string path, bool allowUnc)
        {
            string given = WithSeparator(Path.GetFullPath(path));
            string real = given;
            try
            {
                string? volume = Path.GetPathRoot(given);
                if (!string.IsNullOrEmpty(volume)
                    && PathSafety.ResolveLinks(volume, PathSafety.Segments(given, volume.Length), allowUnc, out _, out string? resolved) == LinkWalkStatus.Resolved)
                {
                    real = WithSeparator(resolved!);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // A root that cannot be walked is used as given; requests below it are checked against the same text.
            }

            return new Root(given, real, PathSafety.ProbeIgnoresCase(real));
        }

        private static string WithSeparator(string path)
        {
            return Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
        }
    }
}
