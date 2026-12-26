

using System;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Media;

/// <summary>Whether a media asset is sound or moving pictures.</summary>
/// <remarks>Maps to <c>a:audioFile</c> and <c>a:videoFile</c> (ECMA-376 Part 1, PresentationML).</remarks>
public enum MediaKind
{
    /// <summary>Sound (<c>a:audioFile</c>, <c>a:wavAudioFile</c>).</summary>
    Audio = 0,

    /// <summary>Video (<c>a:videoFile</c>).</summary>
    Video = 1,
}

/// <summary>
/// One embedded audio or video content of a presentation, an item of <see cref="PowerSharp.Presentation.Media"/> (spec 15 section 3.2,
/// FR-MED-001, FR-MED-005). The bytes stay in the package or the blob store until they are asked for.
/// </summary>
/// <remarks>Holds a part that a relationship of the type audio or video (ECMA-376 Part 1) or <c>p14:media</c> ([MS-PPTX]) refers to.</remarks>
public sealed class MediaAsset : ModelNode
{
    private readonly Presentation _home;
    private readonly BinaryPartRegistrar? _registrar;
    private readonly RegisteredBinaryPart? _part;
    private readonly BlobId _id;
    private MediaProbeInfo? _probe;

    internal MediaAsset(Presentation home, BlobId id, long length, string contentType, string? fileExtension)
    {
        _home = home;
        _id = id;
        Length = length;
        ContentType = contentType;
        FileExtension = fileExtension;
    }

    internal MediaAsset(Presentation home, BinaryPartRegistrar registrar, RegisteredBinaryPart part, long length, string contentType, string? fileExtension)
        : this(home, default(BlobId), length, contentType, fileExtension)
    {
        _registrar = registrar;
        _part = part;
    }

    /// <summary>Gets the SHA-256 identity of the bytes. The first read of the identity of an asset of a loaded file reads the part once.</summary>
    public BlobId Data => _part is null ? _id : _registrar!.GetBlobId(_part);

    /// <summary>Gets the content type of the media part, for example <c>video/mp4</c>.</summary>
    public string ContentType { get; }

    /// <summary>Gets whether the asset is sound or video, from its content type.</summary>
    public MediaKind Kind => KindOf(ContentType);

    /// <summary>Gets the number of bytes.</summary>
    public long Length { get; }

    /// <summary>Gets the file extension without the dot, or <see langword="null"/> when none is known.</summary>
    public string? FileExtension { get; }

    /// <summary>Gets the presentation whose <see cref="PowerSharp.Presentation.Media"/> made the asset.</summary>
    internal Presentation Home => _home;

    /// <summary>
    /// Gets the duration, size and codecs that the headers of the content give (FR-MED-080, FR-MED-081): at most 4 MiB are read and nothing is decoded. A partial result is reported as <c>PS1511</c>.
    /// The first use of a part of a loaded file brings it into the blob store once.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    /// <remarks>Reads the headers of ISO/IEC 14496-12, RIFF, ASF and MPEG audio only.</remarks>
    public MediaProbeInfo? Probe
    {
        get
        {
            if (_probe is not null)
            {
                return _probe;
            }

            // The stream of a package part cannot seek to headers at the end, the stream of the store can.
            using Stream content = _home.Blobs.Get(Data).OpenRead();
            MediaProbeInfo probe = MediaProbe.Read(content);
            if (Interlocked.CompareExchange(ref _probe, probe, null) is null)
            {
                Duration ??= probe.Duration;
                if (probe.IsPartial)
                {
                    _home.EditDiagnostics?.Report(DiagnosticDescriptors.MediaProbingIncomplete);
                }
            }

            return _probe;
        }
    }

    /// <summary>Gets or sets the duration that a probe of the bytes found, or <see langword="null"/> when it is not known.</summary>
    internal TimeSpan? Duration { get; set; }

    /// <summary>Gets a value indicating whether the asset is a part of the loaded file.</summary>
    internal bool IsFromPackage => _part is not null;

    /// <summary>Gets the name of the part of the loaded file, or <see langword="null"/> for media that was added.</summary>
    internal PartName? PartName => _part?.Name;

    /// <summary>Gets what a content type is: video, or sound for every other one.</summary>
    /// <param name="contentType">The content type.</param>
    /// <returns>The kind.</returns>
    internal static MediaKind KindOf(string contentType)
    {
        return contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ? MediaKind.Video : MediaKind.Audio;
    }

    /// <summary>Opens the bytes for reading, without copying them into memory (FR-MED-005).</summary>
    /// <returns>A stream that the caller disposes.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public Stream OpenRead()
    {
        // The blob store is asked first so that a disposed presentation is reported for both kinds of asset.
        BlobStore blobs = _home.Blobs;
        return _part is { IsResolved: false } ? _part.Part.OpenRead() : blobs.Get(Data).OpenRead();
    }
}
