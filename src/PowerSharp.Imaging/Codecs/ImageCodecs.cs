// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// The entry of one image format in the codec table: whether the library decodes it and whether it encodes it (spec 14 section 4.10,
/// FR-IMG-190).
/// </summary>
/// <param name="Format">The format.</param>
/// <param name="CanDecode"><see langword="true"/> when <see cref="RasterImage.Decode(ReadOnlySpan{byte}, DecodeOptions?, System.Threading.CancellationToken)"/> decodes the format into a <see cref="RasterImage"/>.</param>
/// <param name="CanEncode"><see langword="true"/> when <see cref="RasterImage.Encode(System.IO.Stream, EncoderOptions, System.Threading.CancellationToken)"/> writes the format.</param>
public readonly record struct ImageCodecInfo(ImageFormat Format, bool CanDecode, bool CanEncode);

/// <summary>
/// The static codec table (spec 14 section 4.10, FR-IMG-190): one entry per image format with <see cref="ImageCodecInfo.CanDecode"/>
/// and <see cref="ImageCodecInfo.CanEncode"/>. The table is fixed when the library is compiled: there is no reflection and no
/// registration at load time, so it is safe under NativeAOT and trimming.
/// </summary>
/// <remarks>
/// A format that can be sniffed (<see cref="ImageSniffer"/>) but not decoded, such as a metafile or SVG, which render through the
/// interpreters of the imaging assembly, has an entry with <see cref="ImageCodecInfo.CanDecode"/> <see langword="false"/>. The table
/// has no entry for <see cref="ImageFormat.Unknown"/>.
/// </remarks>
public static class ImageCodecs
{
    /// <summary>Gets the entries of the table, one per format except <see cref="ImageFormat.Unknown"/>, in the order of <see cref="ImageFormat"/>.</summary>
    public static IReadOnlyList<ImageCodecInfo> All => ImageCodecTable.Default.Entries;

    /// <summary>Gets the entry of a format.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is <see cref="ImageFormat.Unknown"/> or not a defined value.</exception>
    public static ImageCodecInfo Get(ImageFormat format)
    {
        return ImageCodecTable.Default.TryGetEntry(format, out ImageCodecInfo entry)
            ? entry
            : throw new ArgumentOutOfRangeException(nameof(format), format, "The format has no entry in the codec table.");
    }

    /// <summary>Tells whether the library decodes a format into a <see cref="RasterImage"/>.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> when a decoder is in the table; <see langword="false"/> for formats without one, <see cref="ImageFormat.Unknown"/> and undefined values.</returns>
    public static bool CanDecode(ImageFormat format)
    {
        return ImageCodecTable.Default.TryGetEntry(format, out ImageCodecInfo entry) && entry.CanDecode;
    }

    /// <summary>Tells whether the library encodes a format.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> when an encoder is in the table; <see langword="false"/> for formats without one, <see cref="ImageFormat.Unknown"/> and undefined values.</returns>
    public static bool CanEncode(ImageFormat format)
    {
        return ImageCodecTable.Default.TryGetEntry(format, out ImageCodecInfo entry) && entry.CanEncode;
    }
}

/// <summary>
/// The decoders and encoders of the library, by format. The shared instance <see cref="Default"/> is built from explicit lists: a codec
/// task adds its decoder or encoder to them. Tests build tables of their own.
/// </summary>
internal sealed class ImageCodecTable
{
    private readonly IImageDecoder?[] _decoders;
    private readonly IImageEncoder?[] _encoders;
    private readonly ReadOnlyCollection<ImageCodecInfo> _entries;

    /// <summary>Initializes a table.</summary>
    /// <param name="decoders">The decoders, one per format at most.</param>
    /// <param name="encoders">The encoders, one per format at most.</param>
    /// <exception cref="ArgumentException">Two decoders or two encoders have the same format, or one has <see cref="ImageFormat.Unknown"/> or an undefined format.</exception>
    internal ImageCodecTable(IEnumerable<IImageDecoder> decoders, IEnumerable<IImageEncoder> encoders)
    {
        ArgumentNullException.ThrowIfNull(decoders);
        ArgumentNullException.ThrowIfNull(encoders);
        ImageFormat[] formats = Enum.GetValues<ImageFormat>();
        int slots = 0;
        foreach (ImageFormat format in formats)
        {
            slots = Math.Max(slots, (int)format + 1);
        }

        _decoders = new IImageDecoder?[slots];
        _encoders = new IImageEncoder?[slots];
        foreach (IImageDecoder decoder in decoders)
        {
            Place(_decoders, SlotOf(decoder.Format), decoder, "decoder");
        }

        foreach (IImageEncoder encoder in encoders)
        {
            Place(_encoders, SlotOf(encoder.Format), encoder, "encoder");
        }

        var entries = new List<ImageCodecInfo>(formats.Length);
        foreach (ImageFormat format in formats)
        {
            if (format != ImageFormat.Unknown)
            {
                entries.Add(new ImageCodecInfo(format, _decoders[(int)format] is not null, _encoders[(int)format] is not null));
            }
        }

        _entries = entries.AsReadOnly();
    }

    /// <summary>Gets the table of the library.</summary>
    internal static ImageCodecTable Default { get; } = new([new Png.PngDecoder(), new Jpeg.JpegDecoder(), new Bmp.BmpDecoder(), new Gif.GifDecoder(), new Tiff.TiffDecoder(), new WebP.WebPDecoder(), new Icon.IconDecoder(ImageFormat.Icon), new Icon.IconDecoder(ImageFormat.Cursor)], [new Png.PngEncoder(), new Jpeg.JpegEncoder(), new Bmp.BmpEncoder(), new Gif.GifEncoder(), new Tiff.TiffEncoder(), new WebP.WebPEncoder()]);

    /// <summary>Gets the entries in the order of <see cref="ImageFormat"/>, without <see cref="ImageFormat.Unknown"/>.</summary>
    internal IReadOnlyList<ImageCodecInfo> Entries => _entries;

    /// <summary>Gets the decoder of a format, or <see langword="null"/> when the table has none (also for <see cref="ImageFormat.Unknown"/>).</summary>
    internal IImageDecoder? GetDecoder(ImageFormat format)
    {
        return IsListed(format) ? _decoders[(int)format] : null;
    }

    /// <summary>Gets the encoder of a format, or <see langword="null"/> when the table has none (also for <see cref="ImageFormat.Unknown"/>).</summary>
    internal IImageEncoder? GetEncoder(ImageFormat format)
    {
        return IsListed(format) ? _encoders[(int)format] : null;
    }

    /// <summary>Gets the entry of a format; <see langword="false"/> for <see cref="ImageFormat.Unknown"/> and undefined values.</summary>
    internal bool TryGetEntry(ImageFormat format, out ImageCodecInfo entry)
    {
        if (!IsListed(format))
        {
            entry = default;
            return false;
        }

        entry = new ImageCodecInfo(format, _decoders[(int)format] is not null, _encoders[(int)format] is not null);
        return true;
    }

    private bool IsListed(ImageFormat format)
    {
        return format != ImageFormat.Unknown && (uint)format < (uint)_decoders.Length && Enum.IsDefined(format);
    }

    private int SlotOf(ImageFormat format)
    {
        if (!IsListed(format))
        {
            throw new ArgumentException("A codec must name a defined format other than Unknown.");
        }

        return (int)format;
    }

    private static void Place<T>(T?[] slots, int slot, T codec, string kind)
        where T : class
    {
        if (slots[slot] is not null)
        {
            throw new ArgumentException("The table has two " + kind + "s for one format.");
        }

        slots[slot] = codec;
    }
}
