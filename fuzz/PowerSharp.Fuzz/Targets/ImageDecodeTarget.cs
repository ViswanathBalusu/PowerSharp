// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The raster decoders (spec 14 TR-IMG-017) through <see cref="RasterImage.Decode(ReadOnlySpan{byte}, DecodeOptions)"/>, with the limits
/// of the run: any bytes either give an image or a PowerSharp exception.
/// </summary>
internal sealed class ImageDecodeTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "image-decode";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } = ["GIF89a", "BM", "II*\0", "MM\0*", "II+\0", "\0\0\u0001\0", "PNG", "JFIF"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var options = new DecodeOptions { Limits = ImageLimits.From(scope.Limits) };
        using var image = RasterImage.Decode(input, options);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int rowBytes = (int)image.PixelFormat.GetRowBytes(image.Width);
        for (int y = 0; y < image.Height; y++)
        {
            hash.AppendData(image.GetRowSpan(y)[..rowBytes]);
        }

        string digest = string.Create(CultureInfo.InvariantCulture, $"{image.Width}x{image.Height} {image.PixelFormat} {Convert.ToHexString(hash.GetHashAndReset())}");
        return new FuzzRunResult(image.Height, TextInput.Ok, digest);
    }

    private static ReadOnlyMemory<byte>[] CreateSeeds()
    {
        using var image = RasterImage.Create(9, 7, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y).Fill((byte)(y * 40));
        }

        EncoderOptions[] encoders =
        [
            new PngEncoderOptions(), new BmpEncoderOptions(), new BmpEncoderOptions(BmpBitsPerPixel.Bpp4), new GifEncoderOptions(),
            new TiffEncoderOptions(), new TiffEncoderOptions(TiffCompression.PackBits), new TiffEncoderOptions(TiffCompression.Deflate),
        ];
        List<ReadOnlyMemory<byte>> seeds = [];
        foreach (EncoderOptions options in encoders)
        {
            using var output = new MemoryStream();
            image.Encode(output, options);
            seeds.Add(output.ToArray());
        }

        return [.. seeds];
    }
}
