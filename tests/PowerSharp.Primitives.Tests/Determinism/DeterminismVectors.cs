// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Tests.Numerics;

namespace PowerSharp.Primitives.Tests.Determinism;

/// <summary>The results of one input: a hash of their IEEE 754 bit patterns, and what they are for the report.</summary>
/// <param name="Description">The function, its input and its results.</param>
/// <param name="Bits">The bit patterns of the results.</param>
internal sealed record DeterminismVector(string Description, ulong[] Bits);

/// <summary>
/// The 100,000 inputs whose results have to be the same bits on every platform (T04.11.01, TR-CORE-007, NFR-CORE-008): conversions of units, transforms and their
/// decomposition, resolved colors, HSL, contrast, CIEDE2000 and the functions of <see cref="DeterministicMath"/>. The inputs come from one seed and only use exact arithmetic.
/// </summary>
/// <remarks>
/// <para>
/// The golden file has the SHA-256 of all results, and for finding a difference a line for every block of <see cref="BlockSize"/> inputs: 64 bits of the hash of all
/// results up to the end of the block, and one character for each input in it, six bits of a running hash. The hashes of the blocks agree up to a block and differ from it
/// on, so <see cref="FindFirstDifference"/> bisects to the block; in it the first character that differs names the input. A character agrees by chance once in 64 times; then
/// the next input is named, which the report says.
/// </para>
/// </remarks>
internal static class DeterminismVectors
{
    /// <summary>The number of inputs.</summary>
    internal const int Count = 100_000;

    /// <summary>The number of inputs of a line of the golden file.</summary>
    internal const int BlockSize = 160;

    private const ulong Seed = 0x5053_4445_5445_524DUL;
    private const string Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private static readonly OneAccentContext s_context = new();

    /// <summary>Computes the vector of an input. It depends on the index alone, so that a report can compute a single one again.</summary>
    internal static DeterminismVector Compute(int index)
    {
        // The state of the generator is an output of another one, so that the sequences of neighbouring inputs have nothing in common.
        SplitMix64 rng = new(new SplitMix64(Seed + (ulong)index).Next());
        return (index % 10) switch
        {
            0 => Lengths(rng),
            1 => AnglesAndRatios(rng),
            2 => Transforms(rng),
            3 => Ellipses(rng),
            4 => ResolvedColors(rng),
            5 => HslColors(rng),
            6 => Contrast(rng),
            7 => ColorDifferences(rng),
            8 => Trigonometry(rng),
            _ => Exponentials(rng),
        };
    }

    /// <summary>Makes the golden text of all inputs.</summary>
    /// <param name="compute">Computes a vector; <see cref="Compute"/>, or one that changes a result on purpose.</param>
    internal static string CreateGolden(Func<int, DeterminismVector> compute)
    {
        ulong[][] vectors = new ulong[Count][];
        _ = Parallel.For(0, Count, i => vectors[i] = compute(i).Bits);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var blocks = new StringBuilder();
        byte[] buffer = new byte[8];
        ulong running = FnvOffset;
        for (int start = 0; start < Count; start += BlockSize)
        {
            var checks = new StringBuilder();
            for (int i = start; i < Math.Min(Count, start + BlockSize); i++)
            {
                foreach (ulong bits in vectors[i])
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(buffer, bits);
                    hash.AppendData(buffer);
                    foreach (byte value in buffer)
                    {
                        running = (running ^ value) * FnvPrime;
                    }
                }

                checks.Append(Digits[(int)((running >> 32) & 63)]);
            }

            blocks.Append(CultureInfo.InvariantCulture, $"{Convert.ToHexStringLower(hash.GetCurrentHash().AsSpan(0, 8))} {checks}\n");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{Convert.ToHexStringLower(hash.GetHashAndReset())}\n{blocks}");
    }

    /// <summary>Finds the first input whose results differ between two golden texts.</summary>
    /// <returns>The index, or -1 when the texts are the same.</returns>
    internal static int FindFirstDifference(string expected, string actual)
    {
        string[] left = expected.Split('\n');
        string[] right = actual.Split('\n');
        if (left[0] == right[0])
        {
            return -1;
        }

        // The line of block b is b + 1. Every block before the first difference has the same hash, every one from it on another.
        int low = 0;
        int high = (Count - 1) / BlockSize;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (left[middle + 1][..16] == right[middle + 1][..16])
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        int offset = left[low + 1].AsSpan(17).CommonPrefixLength(right[low + 1].AsSpan(17));
        return Math.Min((low * BlockSize) + offset, Count - 1);
    }

    /// <summary>Describes the first difference between two golden texts.</summary>
    internal static string Report(string expected, string actual, Func<int, DeterminismVector> compute)
    {
        int index = FindFirstDifference(expected, actual);
        return index < 0
            ? "The results are those of the golden file."
            : string.Create(
                CultureInfo.InvariantCulture,
                $"The results differ from the golden file, first at input {index} (once in 64 times at the one before it) on {RuntimeInformation.RuntimeIdentifier}: {compute(index).Description}");
    }

    private static DeterminismVector Lengths(SplitMix64 rng)
    {
        double value = rng.NextSigned() * (1 << rng.NextInt(12));
        double dpi = 72 + rng.NextInt(529);
        var unit = (LengthUnit)rng.NextInt(Enum.GetValues<LengthUnit>().Length);
        var length = Length.From(value, unit, dpi);
        return Describe(
            $"Length.From({value:R}, {unit}, {dpi:R})",
            [length.Emu, length.ToPoints(), length.ToInches(), length.ToCentimeters(), length.ToMillimeters(), length.ToPicas(), length.ToPixels(dpi), length.ToPagePoints(), length.ToMasterUnits(), length.ToHundredthsOfMillimeter(), (length * value).Emu]);
    }

    private static DeterminismVector AnglesAndRatios(SplitMix64 rng)
    {
        double degrees = rng.NextSigned() * 1080;
        double fraction = rng.NextSigned() * 4;
        var angle = Angle.FromDegrees(degrees);
        var ratio = Ratio.FromFraction(fraction);
        (double sin, double cos) = angle.SinCos();
        return Describe(
            $"Angle.FromDegrees({degrees:R}), Ratio.FromFraction({fraction:R})",
            [angle.Units, angle.Degrees, angle.Radians, Angle.FromRadians(degrees / 60).Units, angle.Normalize().Units, sin, cos, ratio.Units, ratio.Percent, ratio.ToFraction(), ratio.Of(new Length(rng.NextInt(100_000_000))).Emu]);
    }

    private static DeterminismVector Transforms(SplitMix64 rng)
    {
        var angle = new Angle(rng.NextInt(Angle.FullCircleUnits));
        var center = new PointF(Single(rng, 1000), Single(rng, 1000));
        var source = new RectangleF(Single(rng, 1000), Single(rng, 1000), 1 + rng.NextInt(1000), 1 + rng.NextInt(1000));
        var target = new RectangleF(Single(rng, 1000), Single(rng, 1000), 1 + rng.NextInt(1000), 1 + rng.NextInt(1000));
        Matrix3x2 rotation = Affine.Rotation(angle, center);
        Matrix3x2 scale = Affine.RectToRect(source, target);
        Matrix3x2 both = scale * rotation;
        RectangleF bounds = Affine.TransformBounds(source, both);
        _ = Affine.TryInvert(both, out Matrix3x2 inverse);
        AffineDecomposition parts = Affine.Decompose(both);
        Matrix3x2 again = parts.ToMatrix();
        return Describe(
            $"rotation by {angle.Units} about {center}, then {source} to {target}",
            [
                .. Elements(rotation), .. Elements(scale), .. Elements(both), .. Elements(inverse), .. Elements(again), bounds.X, bounds.Y, bounds.Width, bounds.Height,
                parts.Translation.X, parts.Translation.Y, parts.ScaleX, parts.ScaleY, parts.RotationRadians, parts.SkewFactor, parts.SkewRadians, parts.Rotation.Units,
            ]);
    }

    private static DeterminismVector Ellipses(SplitMix64 rng)
    {
        float radiusX = 1 + rng.NextInt(2000);
        float radiusY = 1 + rng.NextInt(2000);
        double angle = rng.NextSigned() * 7;
        PointF point = EllipseMath.PointAt(radiusX, radiusY, angle);
        return Describe(
            $"ellipse {radiusX:R} by {radiusY:R} at {angle:R}",
            [point.X, point.Y, EllipseMath.ParametricFromPolar(radiusX, radiusY, angle), EllipseMath.PolarFromParametric(radiusX, radiusY, angle)]);
    }

    private static DeterminismVector ResolvedColors(SplitMix64 rng)
    {
        ColorSpec spec = rng.NextInt(4) switch
        {
            0 => ColorSpec.FromSrgb(Rgb(rng)),
            1 => ColorSpec.FromScRgb(new Ratio(rng.NextInt(100_001)), new Ratio(rng.NextInt(100_001)), new Ratio(rng.NextInt(100_001))),
            2 => ColorSpec.FromHsl(new Angle(rng.NextInt(Angle.FullCircleUnits)), new Ratio(rng.NextInt(100_001)), new Ratio(rng.NextInt(100_001))),
            _ => ColorSpec.FromScheme(SchemeColor.Accent1),
        };
        for (int i = rng.NextInt(4); i >= 0; i--)
        {
            // Ratios up to 200% for modulations, of both signs for offsets; the resolver clamps.
            var kind = (ColorTransformKind)rng.NextInt(Enum.GetValues<ColorTransformKind>().Length);
            var transform = new ColorTransform(kind, 0);
            spec = spec.AddTransform(transform.HasValue ? transform with { Value = rng.NextInt(200_001) - (rng.NextInt(3) == 0 ? 100_000 : 0) } : transform);
        }

        ColorF color = ColorResolver.Resolve(spec, s_context);
        return Make(spec.ToString(), Components(color));
    }

    private static DeterminismVector HslColors(SplitMix64 rng)
    {
        double r = rng.NextUnit();
        double g = rng.NextUnit();
        double b = rng.NextUnit();
        HslConversion.RgbToHsl(r, g, b, out double hue, out double saturation, out double lightness);
        HslConversion.HslToRgb(hue, saturation, 1 - lightness, out double r2, out double g2, out double b2);
        return Describe($"HSL of ({r:R}, {g:R}, {b:R})", [hue, saturation, lightness, r2, g2, b2, SrgbTransfer.Decode(r), SrgbTransfer.Encode(g)]);
    }

    private static DeterminismVector Contrast(SplitMix64 rng)
    {
        var first = Quantization.ToColorF(Rgb(rng));
        ColorF second = Quantization.ToColorF(Rgb(rng)) with { A = (float)rng.NextUnit() };
        return Describe($"contrast of {second} on {first}", [ColorMetrics.RelativeLuminance(first), ColorMetrics.ContrastRatio(second, first), ColorMetrics.ContrastRatio(first, first with { R = second.R })]);
    }

    private static DeterminismVector ColorDifferences(SplitMix64 rng)
    {
        Rgb24 first = Rgb(rng);

        // Near colors take other branches of the hue difference than far ones.
        Rgb24 second = rng.NextBool() ? Rgb(rng) : first with { G = (byte)(first.G ^ rng.NextInt(8)), B = (byte)(first.B ^ rng.NextInt(8)) };
        var lab = Cielab.FromSrgb(first);
        return Describe($"CIEDE2000 of {first} and {second}", [lab.L, lab.A, lab.B, ColorMetrics.DeltaE2000(first, second), ColorMetrics.DeltaE2000(Cielab.FromSrgb(second), lab)]);
    }

    private static DeterminismVector Trigonometry(SplitMix64 rng)
    {
        double x = Math.ScaleB(rng.NextSigned(), rng.NextInt(60) - 20);
        double y = Math.ScaleB(rng.NextSigned(), rng.NextInt(60) - 20);
        double unit = rng.NextSigned();
        (double sin, double cos) = DeterministicMath.SinCos(x);
        (double sinDegrees, double cosDegrees) = DeterministicMath.SinCosDegrees(y);
        return Describe(
            $"trigonometric functions of {x:R}, {y:R} and {unit:R}",
            [sin, cos, sinDegrees, cosDegrees, DeterministicMath.Tan(x), DeterministicMath.Atan(x), DeterministicMath.Atan2(y, x), DeterministicMath.Asin(unit), DeterministicMath.Hypot(x, y)]);
    }

    private static DeterminismVector Exponentials(SplitMix64 rng)
    {
        double x = rng.NextSigned() * 700;
        double positive = Math.ScaleB(1 + rng.NextUnit(), rng.NextInt(200) - 100);
        double exponent = rng.NextSigned() * 8;
        return Describe(
            $"exponential functions of {x:R}, {positive:R} and {exponent:R}",
            [DeterministicMath.Exp(x), DeterministicMath.Log(positive), DeterministicMath.Log10(positive), DeterministicMath.Pow(positive, exponent), DeterministicMath.Cbrt(x), DeterministicMath.Pow(rng.NextUnit(), 2.4)]);
    }

    private static DeterminismVector Describe(FormattableString input, double[] results)
    {
        return Make(input.ToString(CultureInfo.InvariantCulture), results);
    }

    private static DeterminismVector Make(string input, double[] results)
    {
        // A NaN has one meaning and many bit patterns, and which one an operation gives differs between processors.
        return new DeterminismVector(
            input + " = " + string.Join(", ", results.Select(static value => value.ToString("R", CultureInfo.InvariantCulture))),
            [.. results.Select(static value => BitConverter.DoubleToUInt64Bits(double.IsNaN(value) ? double.NaN : value))]);
    }

    private static float Single(SplitMix64 rng, int range)
    {
        return (float)(rng.NextSigned() * range);
    }

    private static Rgb24 Rgb(SplitMix64 rng)
    {
        return new Rgb24((byte)rng.NextInt(256), (byte)rng.NextInt(256), (byte)rng.NextInt(256));
    }

    private static double[] Elements(Matrix3x2 m)
    {
        return [m.M11, m.M12, m.M21, m.M22, m.M31, m.M32];
    }

    private static double[] Components(ColorF color)
    {
        return [color.R, color.G, color.B, color.A];
    }

    /// <summary>A theme with one accent.</summary>
    private sealed class OneAccentContext : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return slot == SchemeColor.Accent1 ? ColorSpec.FromHex("4472C4") : null;
        }
    }
}
