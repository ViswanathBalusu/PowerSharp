// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The image sniffer (spec 14 TR-IMG-017, T14.27.03): <see cref="ImageSniffer.DetectFormat"/> and both forms of
/// <c>ImageSniffer.TryIdentify</c>. The span and the stream must answer alike.
/// </summary>
internal sealed class SnifferTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(static () =>
    [
        .. RasterCodecTarget.Png().Seeds.Take(1), .. RasterCodecTarget.Jpeg().Seeds.Take(1), .. RasterCodecTarget.Gif().Seeds, .. RasterCodecTarget.Bmp().Seeds.Take(1),
        .. RasterCodecTarget.Tiff().Seeds.Take(1), .. RasterCodecTarget.Ico().Seeds, .. RasterCodecTarget.WebP().Seeds.Take(2),
        .. MetafileFormatTarget.Emf().Seeds, .. MetafileFormatTarget.Wmf().Seeds, "<?xml version='1.0'?><!-- a --><svg xmlns='http://www.w3.org/2000/svg' width='3cm' viewBox='0 0 4 4'/>"u8.ToArray(),
        new byte[] { 0, 0, 0, 24, 0x66, 0x74, 0x79, 0x70, 0x61, 0x76, 0x69, 0x66, 0, 0, 0, 0, 0x61, 0x76, 0x69, 0x66, 0x6D, 0x69, 0x66, 0x31 },
    ]);

    public string Name => "image-sniffer";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Image;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } = ["<svg", "<?xml", "<!--", "ftypavif", "ftypheic", "ftypmif1", " EMF", "\u00d7\u00cd\u00c6\u009a", "8BPS", "\u001f\u008b"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ImageFormat format = ImageSniffer.DetectFormat(input);
        bool identified = ImageSniffer.TryIdentify(input, out ImageInfo? info);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        bool fromStream = ImageSniffer.TryIdentify(stream, out ImageInfo? streamInfo);
        if (identified != fromStream || !Equals(info, streamInfo) || stream.Position != 0)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"The span gives {identified} {info}; the stream gives {fromStream} {streamInfo} and stops at {stream.Position}."));
        }

        // A format can be told by its first bytes while the header that gives the size is missing or damaged.
        string outcome = format == ImageFormat.Unknown ? "unknown" : identified ? format.ToString() : format + " unidentified";
        return new FuzzRunResult(format == ImageFormat.Unknown ? 0 : 1, outcome, string.Create(CultureInfo.InvariantCulture, $"{format} {info}"));
    }
}
