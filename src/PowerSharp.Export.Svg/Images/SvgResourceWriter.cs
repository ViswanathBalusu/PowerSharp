// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Images;

/// <summary>
/// Saves images and linked fonts as files and gives the URL that a document names each with (T29.07.02, FR-SVG-052, FR-SVG-064, spec 29 section 6.6).
/// </summary>
/// <remarks>
/// A shared writer belongs to a deck: a resource whose content was saved for an earlier page is not saved again. Without sharing every page saves its
/// own files, and a path that is taken gets <c>-2</c>, <c>-3</c>, … before its extension.
/// </remarks>
internal sealed class SvgResourceWriter
{
    private readonly IExportOutput _output;
    private readonly Func<SvgResource, string>? _url;
    private readonly bool _shared;
    private readonly HashSet<string> _taken = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Path, BlobId Content), string> _saved = [];

    /// <summary>Creates a writer.</summary>
    /// <param name="output">The output of the files.</param>
    /// <param name="url">Gives the URL of a file, or <see langword="null"/> for the percent-encoded path.</param>
    /// <param name="shared">Whether the pages of a deck share files.</param>
    public SvgResourceWriter(IExportOutput output, Func<SvgResource, string>? url = null, bool shared = false)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _url = url;
        _shared = shared;
    }

    /// <summary>Gets the number of files that were written.</summary>
    public int FileCount { get; private set; }

    /// <summary>Starts a page; without sharing, the files of the pages before are not used again.</summary>
    public void BeginPage()
    {
        if (!_shared)
        {
            _saved.Clear();
        }
    }

    /// <summary>Saves a file and gives its URL.</summary>
    /// <param name="kind">The kind of the resource.</param>
    /// <param name="path">The suggested relative path, with <c>/</c> between its segments.</param>
    /// <param name="mediaType">The media type of the content.</param>
    /// <param name="content">The bytes.</param>
    /// <returns>The URL, as <see cref="SvgExportOptions.ResourceUrl"/> returned it.</returns>
    /// <exception cref="ArgumentException">The path is not a safe relative path.</exception>
    /// <exception cref="InvalidOperationException"><see cref="SvgExportOptions.ResourceUrl"/> returned <see langword="null"/>.</exception>
    public string Write(SvgResourceKind kind, string path, string mediaType, ReadOnlySpan<byte> content)
    {
        var id = BlobId.Compute(content);
        if (_saved.TryGetValue((path, id), out string? known))
        {
            return known;
        }

        (string taken, string href) = Reserve(kind, path, mediaType, id);
        WriteFile(taken, mediaType, content);
        _saved.Add((path, id), href);
        return href;
    }

    /// <summary>Takes a path and asks for its URL; the file is written later with <see cref="WriteFile"/>.</summary>
    /// <param name="kind">The kind of the resource.</param>
    /// <param name="path">The suggested relative path.</param>
    /// <param name="mediaType">The media type of the content.</param>
    /// <param name="content">The identity of the content.</param>
    /// <returns>The path of the file and its URL.</returns>
    public (string Path, string Href) Reserve(SvgResourceKind kind, string path, string mediaType, BlobId content)
    {
        ExportPathValidator.Validate(path, nameof(path));
        ArgumentNullException.ThrowIfNull(mediaType);
        string taken = Unique(path);
        string href = _url is null
            ? EncodePath(taken)
            : _url(new SvgResource(kind, taken, mediaType, content)) ?? throw new InvalidOperationException("ResourceUrl returned null for " + taken + ".");
        return (taken, href);
    }

    /// <summary>Writes the bytes of a reserved path.</summary>
    /// <param name="path">The path that <see cref="Reserve"/> gave.</param>
    /// <param name="mediaType">The media type of the content.</param>
    /// <param name="content">The bytes.</param>
    public void WriteFile(string path, string mediaType, ReadOnlySpan<byte> content)
    {
        ArgumentNullException.ThrowIfNull(path);
        using Stream file = _output.CreateFile(path, mediaType);
        file.Write(content);
        FileCount++;
    }

    /// <summary>Percent-encodes a relative path: every byte of its UTF-8 form but the unreserved characters of RFC 3986 and the separators.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The URL reference.</returns>
    public static string EncodePath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var url = new StringBuilder(path.Length);
        foreach (byte b in Encoding.UTF8.GetBytes(path))
        {
            char c = (char)b;
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '/')
            {
                _ = url.Append(c);
            }
            else
            {
                _ = url.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return url.ToString();
    }

    private string Unique(string path)
    {
        int dot = path.LastIndexOf('.');
        if (dot <= path.LastIndexOf('/') + 1)
        {
            dot = path.Length;
        }

        string candidate = path;
        for (int suffix = 2; !_taken.Add(candidate); suffix++)
        {
            candidate = string.Create(CultureInfo.InvariantCulture, $"{path.AsSpan(0, dot)}-{suffix}{path.AsSpan(dot)}");
        }

        return candidate;
    }
}
