// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// One file of a web export (spec 30 section 3.6): its relative export path, its media type and the way its bytes are produced. The pipeline hands
/// each file to the sink once (FR-WEB-200), and the sink calls <see cref="WriteAsync"/> to take the bytes. A file that comes from a template renders
/// when it is written, so only one file's text is in memory at a time.
/// </summary>
/// <remarks>
/// The sketch of spec 30 section 3.6 makes this an abstract class; IR-WEB-004 requires every public type except four interfaces to be a sealed class, so
/// the type is sealed and the bytes come from a function that only the library supplies. <see cref="WebOutput"/> makes the files for templates, images,
/// media, fonts and text the same way, and a file is registered in one output only through it.
/// </remarks>
public sealed class WebOutputFile
{
    private readonly Func<Stream, CancellationToken, ValueTask> _write;

    internal WebOutputFile(string path, string mediaType, Func<Stream, CancellationToken, ValueTask> write)
    {
        ExportPathValidator.Validate(path, nameof(path));
        ArgumentException.ThrowIfNullOrEmpty(mediaType);
        ArgumentNullException.ThrowIfNull(write);
        Path = path;
        MediaType = mediaType;
        _write = write;
    }

    /// <summary>Gets the relative export path of the file, with forward slashes (the rules of <see cref="ExportPathValidator"/>).</summary>
    public string Path { get; }

    /// <summary>Gets the media type of the file, for example <c>text/html</c>.</summary>
    public string MediaType { get; }

    /// <summary>Writes the bytes of the file to a stream.</summary>
    /// <param name="destination">The stream that takes the bytes.</param>
    /// <param name="ct">The token that cancels the write.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="WebTemplateException">A template file fails to render (<c>PS3014</c>) or exceeds a limit (<c>PS3016</c>); nothing has been written to <paramref name="destination"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public ValueTask WriteAsync(Stream destination, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return _write(destination, ct);
    }
}
