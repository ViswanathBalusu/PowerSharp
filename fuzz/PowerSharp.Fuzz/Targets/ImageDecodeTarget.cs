// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The raster decoders (spec 14 TR-IMG-017) through <see cref="RasterImage.Decode(ReadOnlySpan{byte}, DecodeOptions, CancellationToken)"/>, with the limits
/// of the run: any bytes either give an image or a PowerSharp exception.
/// </summary>
internal sealed class ImageDecodeTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    // Small files of another encoder (libwebp): a lossy image and one with a compressed alpha chunk.
    private const string LossyWebP =
        "UklGRgoBAABXRUJQVlA4IP4AAACQBwCdASohACkAP5nI22a5MSw+I4oDwDMJbACsMoRzD7z5m4UB8vEdjHcFXJgLfx1QMGepFwmGMbOMUv+MCJmtwTxd9gAA/ujb1IRThuqYJHDKB8MAN8t+DKdmR5" +
        "4sOvq3KESnBtpgLiHGtWcEAbk8At1AyB80ZaUA4FdwSkZbG5T1XqQSKI0AcbdxNqSPdfUNgFYHuneB5nO1faNpuVqewJd7yz8fzLN6UkGdxk/TvqAwRWrFn9nkttTMaeWaFPtLGr+/4dkYA6KPz9Fk" +
        "cHllvl/j96d/XM3AWQFUtQqwBcrQzvjgALsCJxI37XgC7Dry4nmiGZhTEILpiEkEAA==";

    private const string AlphaWebP =
        "UklGRmACAABXRUJQVlA4WAoAAAAQAAAAHAAAEgAAQUxQSIcAAAANgGLb2rLs4g7J3d19AO7SNX/jYQRfJNEYBIvkNE387u6uNSImAECtLcD3PSbI+0/4ZEG79hmffEyQ958AoMhisdwt0aDnj9OGk5" +
        "gWt0sF6zUagPm1LZAGDha+rYh2dcanvw0dbRDY9Ks4p9Kv2adsACTxGrpDFsuQA3YnEFt3TvDqSx/+LwAAVlA4ILIBAABQCACdASodABMAPm0wlEekIqIhKAgAgA2JbADBDoRgDiA9szAGuA3gDeMP" +
        "KIuwCtqc6maWgiWB1716Wzl5qb+19dMLXMmEDtr9w4AA/v92kRZGh/+lh/ho8HQ8OIOj2/8h9Df/nvRTaW2ORCv520p/yM2qpxWTz1JpAkytbr2BNE+V6k60FD012wAW+jwv8ztmijB1RzOH/8r+qg" +
        "fQH/MBG0Fj/GDbattNtyDOqJlyzly7bQOcajjA2acK1/3pTUiK/hqHSh3TTeyIpjxbuIZS0n+9lO/TuF7D7zdkC+jpZq0jUTfnS4qeMkunzjkx0IlejB8Yx939CZeD+O2ggMOg804rGToWbYCstyNn" +
        "xCpLvqqsEtTk06rufAIkJRPK1PMD1um10goIOuge4C81Ur++F/xTwSFNpTfmdfdB9Gd+wQtcnsTvrUXbMB9OWLucv/tMKvasHJKVFJKUZUef7V/zaZzdtnxqrusx6V/8m/LwPmInz9v8sc/6OC3Kjz" +
        "/rJSLouD/FY36HkJl4vZ+wCf6QE3vy4jDRwfPx4zjqP4D/ENvdNJCEO8J533+K/wqfYAAAAA==";

    public string Name => "image-decode";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } = ["GIF89a", "BM", "II*\0", "MM\0*", "II+\0", "\0\0\u0001\0", "PNG", "JFIF", "RIFF", "WEBPVP8L", "VP8 ", "VP8X", "ALPH", "ANIM", "ANMF"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        // A few bytes may state hundreds of millions of pixels, which the limits of the run allow and its memory budget does not: the
        // pixel limit is lower here, and refuses.
        var limits = ImageLimits.From(scope.Limits);
        var options = new DecodeOptions { Limits = limits with { MaxPixels = Math.Min(limits.MaxPixels, 1 << 24), Action = LimitAction.Fail } };
        using var image = RasterImage.Decode(input, options, scope.Cancellation);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int rowBytes = (int)image.PixelFormat.GetRowBytes(image.Width);
        for (int y = 0; y < image.Height; y++)
        {
            hash.AppendData(image.GetRowSpan(y)[..rowBytes]);
        }

        string digest = string.Create(CultureInfo.InvariantCulture, $"{image.Width}x{image.Height} {image.PixelFormat} {Convert.ToHexString(hash.GetHashAndReset())}");
        return new FuzzRunResult(image.Height, TextInput.Ok, digest);
    }

    /// <summary>The WebP files of another encoder.</summary>
    internal static ReadOnlyMemory<byte>[] OtherWebPSeeds()
    {
        return [Convert.FromBase64String(LossyWebP), Convert.FromBase64String(AlphaWebP)];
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
            new WebPEncoderOptions(),
        ];
        List<ReadOnlyMemory<byte>> seeds = [];
        foreach (EncoderOptions options in encoders)
        {
            using var output = new MemoryStream();
            image.Encode(output, options);
            seeds.Add(output.ToArray());
        }

        seeds.AddRange(OtherWebPSeeds());
        return [.. seeds];
    }
}
