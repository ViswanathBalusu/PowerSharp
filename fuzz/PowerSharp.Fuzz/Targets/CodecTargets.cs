// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// One raster format each (spec 14 TR-IMG-017, T14.27.01): PNG, JPEG, GIF, BMP, TIFF, ICO and WebP decoding, with seeds and a dictionary of the
/// format and the structure-aware image mutator (chunks, markers, blocks, directories). The run is that of <see cref="ImageDecodeTarget"/>, so the
/// limits are those of the <c>Untrusted</c> preset.
/// </summary>
internal sealed class RasterCodecTarget : IFuzzTarget
{
    private readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> _seeds;

    private RasterCodecTarget(string name, Func<IReadOnlyList<ReadOnlyMemory<byte>>> seeds, params string[] dictionary)
    {
        Name = name;
        _seeds = new Lazy<IReadOnlyList<ReadOnlyMemory<byte>>>(seeds);
        Dictionary = dictionary;
    }

    public string Name { get; }

    public FuzzInputFormat InputFormat => FuzzInputFormat.Image;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => _seeds.Value;

    public IReadOnlyList<string> Dictionary { get; }

    public bool CheckDeterminism => true;

    public static RasterCodecTarget Png()
    {
        return new(
        "image-png",
        static () => [Encode(new PngEncoderOptions()), Encode(new PngEncoderOptions(PngColorMode.Auto, 16))],
        "IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "pHYs", "tEXt", "zTXt", "iTXt", "eXIf", "acTL", "fcTL", "fdAT", "cICP");
    }

    public static RasterCodecTarget Jpeg()
    {
        return new(
        "image-jpeg",
        static () => [Encode(new JpegEncoderOptions()), Encode(new JpegEncoderOptions(75, ChromaSubsampling.Yuv444, true))],
        "JFIF\0", "Exif\0\0", "Adobe", "ICC_PROFILE\0", "MPF\0", "MM\0*", "II*\0");
    }

    public static RasterCodecTarget Gif()
    {
        return new("image-gif", static () => [Encode(new GifEncoderOptions())], "GIF87a", "GIF89a", "NETSCAPE2.0", "!\u00f9\u0004", "!\u00fe", ";");
    }

    public static RasterCodecTarget Bmp()
    {
        return new(
        "image-bmp",
        static () => [Encode(new BmpEncoderOptions()), Encode(new BmpEncoderOptions(BmpBitsPerPixel.Bpp4)), Encode(new BmpEncoderOptions(BmpBitsPerPixel.Bpp32))],
        "BM", "(\0\0\0", "l\0\0\0", "|\0\0\0", "BGRs", "Win ", "LINK", "MBED");
    }

    public static RasterCodecTarget Tiff()
    {
        return new(
        "image-tiff",
        static () =>
        [
            Encode(new TiffEncoderOptions()), Encode(new TiffEncoderOptions(TiffCompression.PackBits)), Encode(new TiffEncoderOptions(TiffCompression.Deflate)),
            Encode(new TiffEncoderOptions(TiffCompression.None)),
        ],
        "II*\0", "MM\0*", "II+\0", "MM\0+", "\u0000\u0001\u0003\0", "\u0001\u0001\u0004\0", "\u0011\u0001\u0004\0", "J\u0001\u0004\0", "=\u0001\u0003\0");
    }

    public static RasterCodecTarget Ico()
    {
        return new(
        "image-ico",
        static () => [Icon(Encode(new PngEncoderOptions())), Icon(Dib(Encode(new BmpEncoderOptions(BmpBitsPerPixel.Bpp32))))],
        "\0\0\u0001\0", "PNG", "(\0\0\0", "IHDR", "IDAT");
    }

    public static RasterCodecTarget WebP()
    {
        return new(
        "image-webp",
        static () => [Encode(new WebPEncoderOptions()), .. ImageDecodeTarget.OtherWebPSeeds()],
        "RIFF", "WEBP", "VP8 ", "VP8L", "VP8X", "ALPH", "ANIM", "ANMF", "ICCP", "EXIF", "XMP ");
    }

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return new ImageDecodeTarget().Run(input, scope);
    }

    private static ReadOnlyMemory<byte> Encode(EncoderOptions options)
    {
        using var image = RasterImage.Create(9, 7, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width * 4; x++)
            {
                row[x] = (byte)((y * 40) + (x * 7));
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }

    // The bitmap of an icon entry: the DIB without its file header, with twice the height for the mask that follows the pixels.
    private static ReadOnlyMemory<byte> Dib(ReadOnlyMemory<byte> bmp)
    {
        byte[] dib = [.. bmp.Span[14..], .. new byte[4 * 7]];
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), 14);
        return dib;
    }

    private static ReadOnlyMemory<byte> Icon(ReadOnlyMemory<byte> image)
    {
        byte[] icon = [0, 0, 1, 0, 1, 0, 9, 7, 0, 0, 1, 0, 32, 0, 0, 0, 0, 0, 22, 0, 0, 0, .. image.Span];
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(14), image.Length);
        return icon;
    }
}
