// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster;

/// <summary>A rendered page: its pixels in memory, which can be saved as an image file (spec 25 section 3.3). Dispose it to release the pixels.</summary>
/// <remarks>
/// The image keeps the options that it was rendered with, which decide how it is written: PNG after the W3C PNG Specification (Third Edition), with the resolution in the <c>pHYs</c>
/// chunk, TIFF after TIFF 6.0, JPEG after ITU-T T.81. The same image and format give the same bytes on every platform.
/// </remarks>
public sealed class RenderedImage : IDisposable
{
    private readonly ConvertedPixels _pixels;
    private readonly RasterPixelFormat _format;
    private readonly RasterOptions _options;
    private readonly IDiagnosticsSink? _diagnostics;

    internal RenderedImage(ConvertedPixels pixels, RasterPixelFormat format, float dpi, RasterOptions options, long presentationVersion, RasterBackendKind backend, IDiagnosticsSink? diagnostics)
    {
        _pixels = pixels;
        _format = format;
        _options = options;
        _diagnostics = diagnostics;
        Dpi = dpi;
        PresentationVersion = presentationVersion;
        Backend = backend;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width => Pixels.Width;

    /// <summary>Gets the height in pixels.</summary>
    public int Height => Pixels.Height;

    /// <summary>Gets the resolution in dots per inch at which the page has its own size: 72 times the pixels per point of the width.</summary>
    public float Dpi { get; }

    /// <summary>Gets the pixels in straight alpha. An indexed image holds indices into <see cref="Palette"/>. The image belongs to this object.</summary>
    public RasterImage Pixels => _pixels.Image;

    /// <summary>Gets the colours of an indexed image, four bytes per entry (<c>R, G, B, A</c>, straight alpha); empty for the other pixel formats.</summary>
    public ReadOnlyMemory<byte> Palette => _pixels.Palette;

    /// <summary>Gets the version of the presentation that the image shows, or 0 when it was rendered from a display list.</summary>
    public long PresentationVersion { get; }

    /// <summary>Gets the raster backend that drew the page, <see cref="RasterBackendKind.Managed"/> or <see cref="RasterBackendKind.Native"/>.</summary>
    public RasterBackendKind Backend { get; }

    /// <summary>Gets the size, formats, backend and presentation version of the image in one object, for example for the result of a tool. It stays usable after the image is disposed.</summary>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    public RasterImageInfo Info => new(Width, Height, Dpi, _options.Format, _format, Backend, PresentationVersion);

    /// <summary>Gets the pixel format of the output, which <see cref="Pixels"/> holds.</summary>
    internal RasterPixelFormat Format => _format;

    /// <summary>Gets the conversion that made a 1-bit image, which shows what <see cref="BlackWhiteConversion.Auto"/> chose.</summary>
    internal BlackWhiteConversion? BlackWhite => _pixels.BlackWhite;

    /// <summary>Writes the image as a file into a stream, which stays open.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="format">The file format, or <see langword="null"/> for <see cref="RasterOptions.Format"/> of the options that the image was rendered with.</param>
    /// <remarks>Pixels that the file format cannot hold are converted, which <c>PS2508</c> and <c>PS2505</c> report.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not defined.</exception>
    /// <exception cref="FeatureNotSupportedException">The file format cannot be written yet.</exception>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    public void Save(Stream output, RasterFormat? format = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        RasterFormat used = format ?? _options.Format;
        if (!Enum.IsDefined(used))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not defined.");
        }

        ObjectDisposedException.ThrowIf(Pixels.IsDisposed, this);
        RasterEncoder.Write(_pixels, _format, Dpi, used, _options, Reporter(), output);
    }

    /// <summary>
    /// Writes the image to a file, which is replaced when it exists. The format is <see cref="RasterOptions.Format"/> when the options that
    /// the image was rendered with set it, otherwise the one that the extension of the path names.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or the extension has to name the format and does not.</exception>
    /// <exception cref="FeatureNotSupportedException">The file format cannot be written yet; no file is created.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    public void Save(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ObjectDisposedException.ThrowIf(Pixels.IsDisposed, this);
        RasterFormat format = _options.IsFormatSet ? _options.Format : RasterEncoder.FormatOf(path);
        RasterEncoder.RequireSupported(format, Reporter());
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        Save(file, format);
    }

    /// <summary>Gives the bytes of the image as a file.</summary>
    /// <param name="format">The file format, or <see langword="null"/> for <see cref="RasterOptions.Format"/> of the options that the image was rendered with.</param>
    /// <returns>The bytes that <see cref="Save(Stream, RasterFormat?)"/> writes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not defined.</exception>
    /// <exception cref="FeatureNotSupportedException">The file format cannot be written yet.</exception>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    public ReadOnlyMemory<byte> Encode(RasterFormat? format = null)
    {
        using var stream = new MemoryStream();
        Save(stream, format);
        return stream.GetBuffer().AsMemory(0, (int)stream.Length);
    }

    /// <summary>Releases the pixels.</summary>
    public void Dispose()
    {
        Pixels.Dispose();
    }

    private DiagnosticsReporter Reporter()
    {
        return new DiagnosticsReporter(_diagnostics ?? DiagnosticsSinks.Null);
    }
}
