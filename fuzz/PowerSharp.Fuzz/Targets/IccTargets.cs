// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The ICC profile parser and its transforms to sRGB (spec 14 TR-IMG-017, T14.27.03): a profile that parses is turned into transforms of every
/// intent and converts colours and 16-bit pixels.
/// </summary>
internal sealed class IccTarget : IFuzzTarget
{
    private const int Pixels = 9;

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(static () => [IccProfile.Srgb.Data, IccProfile.SrgbV2.Data]);

    public string Name => "icc";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "acsp", "desc", "mluc", "text", "XYZ ", "curv", "para", "mft1", "mft2", "mAB ", "mBA ", "rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC", "kTRC",
        "A2B0", "A2B1", "A2B2", "B2A0", "wtpt", "chad", "RGB ", "GRAY", "CMYK", "Lab ", "CLR", "mntr", "scnr", "prtr", "spac", "\0\u0001\0\0", "\u00ff\u00ff\u00ff\u00ff",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (!IccProfile.TryParse(input, out IccProfile? profile, out _))
        {
            return new FuzzRunResult(0, "rejected", "rejected");
        }

        Span<float> components = stackalloc float[16];
        components.Fill(0.5f);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int count = profile.ComponentCount;
        int converted = 0;
        foreach (IccRenderingIntent intent in Enum.GetValues<IccRenderingIntent>())
        {
            if (!IccTransform.TryToSrgb(profile, intent, out IccTransform? transform))
            {
                continue;
            }

            converted++;
            ushort[] source = new ushort[Pixels * count];
            for (int i = 0; i < source.Length; i++)
            {
                source[i] = (ushort)(i * 65535 / Math.Max(1, source.Length - 1));
            }

            byte[] pixels = new byte[Pixels * 4];
            transform.ConvertPixels16(source, count, pixels, Pixels);
            hash.AppendData(pixels);
            ColorF color = transform.ConvertColor(components[..count]);
            hash.AppendData(BitConverter.GetBytes(color.R));
        }

        scope.Cancellation.ThrowIfCancellationRequested();
        string digest = string.Create(CultureInfo.InvariantCulture, $"{profile.ColorSpace} {profile.Description} {converted} {Convert.ToHexString(hash.GetHashAndReset())}");
        return new FuzzRunResult(count + converted, converted == 0 ? "no-transform" : TextInput.Ok, digest);
    }
}
