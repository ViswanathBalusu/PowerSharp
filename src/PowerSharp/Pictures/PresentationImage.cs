// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures;

/// <summary>
/// One unique image of a presentation (spec 14 section 3.3, FR-IMG-040 to FR-IMG-051): the bytes of the blob store with the SHA-256 identity <see cref="Id"/>, its
/// format and header facts as the sniffer reads them, and the model content that uses it. Byte-identical images are one <see cref="PresentationImage"/>.
/// </summary>
/// <remarks>
/// <para>
/// The bytes are never decoded and never re-encoded: <see cref="OpenRead"/> and <see cref="ReadAllBytes"/> give them exactly as stored (FR-IMG-050).
/// <see cref="Format"/>, <see cref="Info"/> and <see cref="NaturalSize"/> read only the header, on first access, and keep what they read (FR-IMG-051); an image that was
/// added through <see cref="ImageCollection.Add(ReadOnlyMemory{byte}, AddImageOptions?)"/> already knows its format.
/// </para>
/// <para>
/// <see cref="Ref"/> and <see cref="Usages"/> describe the image within its collection and are computed from the current model on every read. The members are safe to
/// read from several threads.
/// </para>
/// </remarks>
public sealed class PresentationImage
{
    // Binary signatures are decided by the first 64 bytes, SVG and SVGZ by at most the first 64 KiB (ImageSniffer.DetectFormat).
    private const int FormatHeadBytes = 64 * 1024;

    // The facts of a header that no sniffer rule identified: only the format, with the values of an image that states nothing.
    private const int UnknownFrameCount = 1;

    private readonly ImageCollection _owner;
    private readonly Lock _gate = new();
    private readonly List<string> _sourcePartNames = [];
    private string? _declaredContentType;
    private ImageFormat? _format;
    private HeaderFacts? _facts;

    /// <summary>Initializes an image of a collection; only <see cref="ImageCollection"/> creates them.</summary>
    /// <param name="owner">The collection.</param>
    /// <param name="id">The identity of the bytes, which the blob store of the presentation holds.</param>
    /// <param name="format">The format when the caller sniffed it already, or <see langword="null"/> to sniff it on first access.</param>
    internal PresentationImage(ImageCollection owner, BlobId id, ImageFormat? format)
    {
        _owner = owner;
        Id = id;
        _format = format;
    }

    /// <summary>Gets the SHA-256 identity of the bytes (<see cref="BlobId"/>), which is how the collection and every <see cref="ImageReference"/> address the image.</summary>
    public BlobId Id { get; }

    /// <summary>
    /// Gets the handle that chapter 10 <c>Blip</c> records store for this image: <see cref="Id"/>, with the content type and the first part name the image was read from as hints.
    /// </summary>
    public ImageReference Reference
    {
        get
        {
            lock (_gate)
            {
                return new ImageReference(Id, _declaredContentType ?? (_format is { } format ? ImageSniffer.GetContentType(format) : null), _sourcePartNames.Count > 0 ? _sourcePartNames[0] : null);
            }
        }
    }

    /// <summary>
    /// Gets the reference agents use for the image (chapter 38 section 4.1, FR-IMG-045): <c>image:</c> followed by the first eight lowercase hexadecimal digits of
    /// <see cref="Id"/>, extended to the shortest prefix that no other image of the collection shares when two images share the first eight digits.
    /// </summary>
    /// <remarks>An image that is no longer in its collection (it was removed) has the eight-digit reference.</remarks>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public string Ref => _owner.GetRef(this);

    /// <summary>
    /// Gets the format of the image, sniffed from its first bytes (FR-IMG-042, FR-IMG-170): <see cref="ImageFormat.Unknown"/> when no signature matches, which only an
    /// image added with <see cref="AddImageOptions.ValidateHeader"/> off or read from a file can have.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public ImageFormat Format
    {
        get
        {
            ImageFormat? known = ReadFormat();
            if (known is { } format)
            {
                return format;
            }

            ImageFormat detected = DetectFormat();
            lock (_gate)
            {
                _format ??= detected;
                return _format.Value;
            }
        }
    }

    /// <summary>
    /// Gets the MIME type written to <c>[Content_Types].xml</c> for the image: the content type the image was read with when a file declared one, otherwise the media
    /// type of <see cref="Format"/> (for example <c>image/png</c>; <c>application/octet-stream</c> for an unknown format).
    /// </summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public string ContentType
    {
        get
        {
            lock (_gate)
            {
                if (_declaredContentType is { } declared)
                {
                    return declared;
                }
            }

            return ImageSniffer.GetContentType(Format);
        }
    }

    /// <summary>Gets the number of bytes of the image. Reading it reads no byte of the image.</summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public long ByteLength => GetSource().Length;

    /// <summary>
    /// Gets what the header of the image states (spec 14 section 3.4, FR-IMG-171): pixel size, resolution, colour type, frames, orientation and vector size. A header that
    /// the sniffer cannot read gives the facts of an image that states nothing: <see cref="Format"/>, zero sizes and resolutions, <see cref="ImageColorType.Unknown"/>.
    /// </summary>
    /// <remarks>Only the header is read, once; pixels are never decoded (FR-IMG-051).</remarks>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public ImageInfo Info => GetFacts().Info;

    /// <summary>
    /// Gets the natural size of the image (FR-IMG-005, spec 14 section 6.1): for a raster image its pixel size divided by its resolution (96 DPI when the header states
    /// none), for a vector image its intrinsic size; <see langword="null"/> when the header is not readable or names no size.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public Size2D? NaturalSize => GetFacts().NaturalSize;

    /// <summary>
    /// Gets every use of the image in document order (FR-IMG-047): picture frames, shape and background picture fills, and relationships of preserved content, on the
    /// slides, then the layouts, the masters, the notes master and the handout master. Empty for an image that nothing uses.
    /// </summary>
    /// <remarks>The list is computed from the current model on every read; it is a snapshot that later edits do not change.</remarks>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public IReadOnlyList<ImageUsage> Usages => _owner.GetUsages(Id);

    /// <summary>Gets the collection the image belongs to.</summary>
    internal ImageCollection Owner => _owner;

    /// <summary>Gets the content type the package declared for the image when it was read, or <see langword="null"/> for an image without one.</summary>
    internal string? DeclaredContentType
    {
        get
        {
            lock (_gate)
            {
                return _declaredContentType;
            }
        }
    }
    /// <summary>Gets the part names the image was read from, in the order the reader met them (spec 14 section 6.2.1); empty for an image added through the API.</summary>
    internal IReadOnlyList<string> SourcePartNames
    {
        get
        {
            lock (_gate)
            {
                return [.. _sourcePartNames];
            }
        }
    }

    /// <summary>Opens a stream over the bytes of the image, exactly as stored (FR-IMG-050).</summary>
    /// <returns>A readable, seekable, read-only stream positioned at the start; the caller disposes it.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public Stream OpenRead()
    {
        return GetSource().OpenRead();
    }

    /// <summary>Returns the bytes of the image exactly as stored (FR-IMG-050), without copying them when they are already in memory.</summary>
    /// <returns>The bytes.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The image is larger than the largest array (<see cref="Array.MaxLength"/> bytes); read it with <see cref="OpenRead"/>.</exception>
    /// <exception cref="IOException">The source of the bytes cannot be read.</exception>
    public ReadOnlyMemory<byte> ReadAllBytes()
    {
        IBlobSource source = GetSource();
        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            return memory;
        }

        long length = source.Length;
        if (length > Array.MaxLength)
        {
            throw new InvalidOperationException("The image has " + length.ToString(CultureInfo.InvariantCulture) + " bytes, more than an array can hold; read it with OpenRead.");
        }

        byte[] bytes = new byte[length];
        using Stream stream = source.OpenRead();
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Returns the eight-digit reference of an image, for an image outside its collection.</summary>
    /// <returns><c>image:</c> and eight hexadecimal digits.</returns>
    internal string ShortRef()
    {
        return "image:" + Id.ToShortString();
    }

    /// <summary>Records a part the image was read from and the content type the package declared for it; the first content type is kept.</summary>
    /// <param name="partName">The part name, or <see langword="null"/>.</param>
    /// <param name="contentType">The declared content type, or <see langword="null"/>.</param>
    internal void AddSource(string? partName, string? contentType)
    {
        lock (_gate)
        {
            if (partName is not null && !_sourcePartNames.Contains(partName))
            {
                _sourcePartNames.Add(partName);
            }

            if (!string.IsNullOrEmpty(contentType))
            {
                _declaredContentType ??= contentType;
            }
        }
    }

    /// <summary>Records the format that a caller sniffed when it added the bytes, unless the image knows its format already.</summary>
    /// <param name="format">The format.</param>
    internal void SetFormatIfUnknown(ImageFormat format)
    {
        lock (_gate)
        {
            _format ??= format;
        }
    }

    private ImageFormat? ReadFormat()
    {
        lock (_gate)
        {
            return _format;
        }
    }

    private IBlobSource GetSource()
    {
        return _owner.GetSource(Id);
    }

    private ImageFormat DetectFormat()
    {
        IBlobSource source = GetSource();
        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            return ImageSniffer.DetectFormat(memory.Span);
        }

        int count = (int)Math.Min(FormatHeadBytes, source.Length);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(Math.Max(count, 1));
        try
        {
            int read;
            using (Stream stream = source.OpenRead())
            {
                read = stream.ReadAtLeast(buffer.AsSpan(0, count), count, throwOnEndOfStream: false);
            }

            return ImageSniffer.DetectFormat(buffer.AsSpan(0, read));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private HeaderFacts GetFacts()
    {
        HeaderFacts? facts = Volatile.Read(ref _facts);
        if (facts is not null)
        {
            return facts;
        }

        IBlobSource source = GetSource();
        ImageInfo? info;
        bool identified;
        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            identified = ImageSniffer.TryIdentify(memory.Span, out info);
        }
        else
        {
            using Stream stream = source.OpenRead();
            identified = ImageSniffer.TryIdentify(stream, out info);
        }

        HeaderFacts created = identified
            ? new HeaderFacts(info!, ImageNaturalSize.FromInfo(info!))
            : new HeaderFacts(Unidentified(Format), null);
        return Interlocked.CompareExchange(ref _facts, created, null) ?? created;
    }

    private static ImageInfo Unidentified(ImageFormat format)
    {
        return new ImageInfo(
            format,
            PixelWidth: 0,
            PixelHeight: 0,
            DpiX: 0,
            DpiY: 0,
            BitsPerSample: 0,
            SamplesPerPixel: 0,
            ImageColorType.Unknown,
            HasAlpha: null,
            UnknownFrameCount,
            IsAnimated: false,
            IsInterlacedOrProgressive: false,
            ExifOrientation.Unspecified,
            HasIccProfile: false,
            IsHdr: false,
            VectorSizePoints: null);
    }

    // What the header states, read once: the facts and the natural size they give.
    private sealed record HeaderFacts(ImageInfo Info, Size2D? NaturalSize);
}
