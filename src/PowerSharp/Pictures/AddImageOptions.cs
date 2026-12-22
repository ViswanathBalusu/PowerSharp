// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Pictures;

/// <summary>How <see cref="ImageCollection"/> takes an image that a caller adds (spec 14 section 3.3, FR-IMG-042 to FR-IMG-044).</summary>
/// <remarks>
/// <para>
/// <see cref="Access"/> follows chapter 05 for streams and files. With <see cref="SourceAccess.LoadIntoMemory"/> the bytes are copied into the blob store, in memory while
/// they fit its budget and otherwise in a temporary file when the store allows that; with <see cref="SourceAccess.CopyToTemp"/> they are copied to a temporary file. In both
/// cases the caller may dispose the stream or change the file as soon as the call returned. With <see cref="SourceAccess.KeepOpen"/> they are read on demand from the caller's
/// seekable stream or from the file, which must stay open and unchanged until the presentation is disposed; a stream that cannot seek is copied as for
/// <see cref="SourceAccess.CopyToTemp"/>.
/// </para>
/// <para>
/// <see cref="TranscodeForCompatibility"/> asks for WebP, AVIF, JPEG XL and HEIC inputs to be stored as PNG or JPEG (spec 14 section 6.2.7). The transcoding needs the image
/// processing service of <c>PowerSharp.Rendering</c>; until it is wired to insertion the original bytes are stored unchanged (IR-IMG-007).
/// </para>
/// </remarks>
/// <param name="ValidateHeader">
/// <see langword="true"/> (the default) to reject data whose format the header sniffer cannot identify with <c>UnsupportedFormatException</c>; <see langword="false"/>
/// to store such data as an image of format <c>Unknown</c>.
/// </param>
/// <param name="Access">How a stream or file is read; see the remarks. The default is <see cref="SourceAccess.LoadIntoMemory"/>.</param>
/// <param name="FileNameHint">The name of the file the bytes came from, or <see langword="null"/>. It never overrides the format the bytes declare (FR-IMG-042).</param>
/// <param name="TranscodeForCompatibility"><see langword="true"/> (the default) to transcode formats that PowerPoint may not display; see the remarks.</param>
public sealed record AddImageOptions(
    bool ValidateHeader = true,
    SourceAccess Access = SourceAccess.LoadIntoMemory,
    string? FileNameHint = null,
    bool TranscodeForCompatibility = true)
{
    /// <summary>
    /// Gets the service that transcodes formats PowerPoint may not display, which <c>PowerSharp.Rendering</c> supplies as
    /// <c>LayoutServices.ImageTranscoder</c>, or <see langword="null"/> (the default) to store every image unchanged (FR-IMG-383).
    /// </summary>
    public IImageTranscoder? Transcoder { get; init; }

    /// <summary>Gets the receiver of the diagnostics of an insertion (PS1417, PS1422), or <see langword="null"/>.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Gets the options that a call without options uses: validate the header, load into memory, no file-name hint, transcode for compatibility.</summary>
    internal static AddImageOptions Default { get; } = new();
}
