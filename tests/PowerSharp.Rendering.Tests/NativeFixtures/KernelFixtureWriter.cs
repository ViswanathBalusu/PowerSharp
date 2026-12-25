// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <summary>One committed kernel fixture: the readable boundary cases and the checksums over all cases.</summary>
internal sealed record KernelFixture(string Cases, string Sums);

/// <summary>
/// The single generator of the cross-language kernel fixtures under <c>native/tests/fixtures/kernels</c> (T26.05.01): it
/// runs the managed kernels on the boundary inputs and on inputs generated from fixed seeds. The generator uses SplitMix64,
/// bit operations and IEEE arithmetic only, and <c>native/crates/ps-geom/tests/math.rs</c> repeats it step for step. The
/// format is described in the README beside the files.
/// </summary>
internal static partial class KernelFixtureWriter
{
    public const string Directory = "native/tests/fixtures/kernels";

    public const int CasesPerFunction = 100_000;

    public const int CasesPerBlock = 1_000;

    // Boundaries of the managed range reductions, repeated here because they are internal to PowerSharp.Primitives.
    private const double Ln2By128Hi = 5.41521234799802186899E-3;
    private const ulong LogOffsetBits = 0x3FE6900000000000;

    private const ulong FnvOffset = 0xCBF29CE484222325;

    /// <summary>A rotation about a point. <c>Matrix3x2.CreateRotation</c> uses the sine of the platform, whose last bit differs.</summary>
    private static Matrix3x2 Turn(float radians, Vector2 center = default)
    {
        (double sine, double cosine) = DeterministicMath.SinCos(radians);
        (float s, float c) = ((float)sine, (float)cosine);
        return new Matrix3x2(c, s, -s, c, (center.X * (1 - c)) + (center.Y * s), (center.Y * (1 - c)) - (center.X * s));
    }

    /// <summary>A horizontal shear, for the same reason.</summary>
    private static Matrix3x2 Skew(float radians)
    {
        return new Matrix3x2(1, 0, (float)DeterministicMath.Tan(radians), 1, 0, 0);
    }

    /// <summary><c>math.txt</c> and <c>math.sums</c>.</summary>
    public static KernelFixture Math()
    {
        var cases = new StringBuilder(128 * 1024);
        var sums = new StringBuilder(64 * 1024);
        Unary(cases, sums, "exp", 1, DeterministicMath.Exp, ExpBoundaries(), ExpInput);
        Unary(cases, sums, "ln", 2, DeterministicMath.Log, LogBoundaries(), LogInput);
        Binary(cases, sums, "pow", 3, DeterministicMath.Pow, PowBoundaries(), PowInput);
        Unary(cases, sums, "sin", 4, DeterministicMath.Sin, TrigBoundaries(), Angle);
        Unary(cases, sums, "cos", 5, DeterministicMath.Cos, TrigBoundaries(), Angle);
        Unary(cases, sums, "tan", 6, DeterministicMath.Tan, TrigBoundaries(), Angle);
        Binary(cases, sums, "atan2", 7, DeterministicMath.Atan2, Atan2Boundaries(), Atan2Input);
        return new KernelFixture(cases.ToString(), sums.ToString());
    }

    private static void Unary(StringBuilder cases, StringBuilder sums, string name, ulong seed, Func<double, double> kernel, List<double> boundaries, Func<Sequence, double> random)
    {
        var sequence = new Sequence(seed);
        ulong inputs = FnvOffset;
        ulong outputs = FnvOffset;
        for (int i = 0; i < CasesPerFunction; i++)
        {
            double x = i < boundaries.Count ? boundaries[i] : random(sequence);
            double result = kernel(x);
            if (i < boundaries.Count)
            {
                cases.Append(CultureInfo.InvariantCulture, $"{name}.{i} {Hex(x)} => {Hex(result)}\n");
            }

            inputs = Fnv(inputs, x);
            outputs = Fnv(outputs, result);
            EndBlock(sums, name, i, ref inputs, ref outputs);
        }
    }

    private static void Binary(StringBuilder cases, StringBuilder sums, string name, ulong seed, Func<double, double, double> kernel, List<(double X, double Y)> boundaries, Func<Sequence, (double X, double Y)> random)
    {
        var sequence = new Sequence(seed);
        ulong inputs = FnvOffset;
        ulong outputs = FnvOffset;
        for (int i = 0; i < CasesPerFunction; i++)
        {
            (double x, double y) = i < boundaries.Count ? boundaries[i] : random(sequence);
            double result = kernel(x, y);
            if (i < boundaries.Count)
            {
                cases.Append(CultureInfo.InvariantCulture, $"{name}.{i} {Hex(x)} {Hex(y)} => {Hex(result)}\n");
            }

            inputs = Fnv(Fnv(inputs, x), y);
            outputs = Fnv(outputs, result);
            EndBlock(sums, name, i, ref inputs, ref outputs);
        }
    }

    private static void EndBlock(StringBuilder sums, string name, int index, ref ulong inputs, ref ulong outputs)
    {
        if ((index + 1) % CasesPerBlock != 0)
        {
            return;
        }

        sums.Append(CultureInfo.InvariantCulture, $"{name}.{index / CasesPerBlock} {inputs:x16} => {outputs:x16}\n");
        inputs = FnvOffset;
        outputs = FnvOffset;
    }

    /// <summary>FNV-1a 64 over the eight bytes of the value's bits, lowest first.</summary>
    private static ulong Fnv(ulong hash, double value)
    {
        return Fnv(hash, BitConverter.DoubleToUInt64Bits(value));
    }

    private static ulong Fnv(ulong hash, ulong bits)
    {
        for (int shift = 0; shift < 64; shift += 8)
        {
            hash = (hash ^ ((bits >> shift) & 0xFF)) * 0x100000001B3;
        }

        return hash;
    }

    private static string Hex(double value)
    {
        return BitConverter.DoubleToUInt64Bits(value).ToString("x16", CultureInfo.InvariantCulture);
    }

    private static double ExpInput(Sequence r)
    {
        switch (r.Below(5))
        {
            case 0:
                return r.Between(-750, 720);
            case 1:
                return r.Between(-1, 1);
            case 2:
                return r.Between(-745.2, -708);
            case 3:
                return r.AnyBits();
            default:
                double k = (double)r.Below(2001) - 1000;
                return r.Near((k + 0.5) * Ln2By128Hi);
        }
    }

    private static double LogInput(Sequence r)
    {
        return r.Below(6) switch
        {
            0 => r.Between(0.5, 2),
            1 => r.Between(0, 1000),
            2 => System.Math.Abs(r.AnyBits()),
            3 => BitConverter.UInt64BitsToDouble(r.Next() >> 12),
            4 => r.Near(BitConverter.UInt64BitsToDouble(LogOffsetBits + (r.Below(129) << 45))),
            _ => r.Near(BitConverter.UInt64BitsToDouble((r.Below(2046) + 1) << 52)),
        };
    }

    private static (double X, double Y) PowInput(Sequence r)
    {
        double x;
        double y;
        switch (r.Below(4))
        {
            case 0:
                x = r.Between(0, 1);
                y = r.Below(2) == 0 ? 2.4 : 1.0 / 2.4;
                break;
            case 1:
                x = r.Between(0, 10);
                y = r.Between(-10, 10);
                break;
            case 2:
                x = r.Between(-20, 20);
                y = System.Math.Truncate(r.Between(-40, 40));
                break;
            default:
                x = r.AnyBits();
                y = r.Below(2) == 0 ? r.Between(-3, 3) : r.AnyBits();
                break;
        }

        return (x, y);
    }

    private static double Angle(Sequence r)
    {
        switch (r.Below(6))
        {
            case 0:
                return r.Between(-10, 10);
            case 1:
                return r.Between(-1_100_000, 1_100_000);
            case 2:
                return r.AnyBits();
            case 3:
                return r.Between(-0.8, 0.8);
            case 4:
                double k = r.Below(4000);
                return r.Sign(r.Near(k * (System.Math.PI / 4)));
            default:
                return r.Sign(r.Near(BitConverter.UInt64BitsToDouble((1043 + r.Below(1004)) << 52)));
        }
    }

    private static (double Y, double X) Atan2Input(Sequence r)
    {
        double y;
        double x;
        switch (r.Below(4))
        {
            case 0:
                y = r.Between(-10, 10);
                x = r.Between(-10, 10);
                break;
            case 1:
                y = r.Between(-1e-3, 1e-3);
                x = r.Between(-1e6, 1e6);
                break;
            case 2:
                y = r.AnyBits();
                x = r.AnyBits();
                break;
            default:
                // A ratio beside a boundary of the arctangent table, in either octant.
                double scale = r.Between(0.001, 1000);
                double ratio = ((2 * r.Below(8)) + 1) / 16.0;
                y = r.Sign(r.Near(ratio * scale));
                x = r.Sign(scale);
                if (r.Below(2) == 0)
                {
                    (y, x) = (x, y);
                }

                break;
        }

        return (y, x);
    }

    /// <summary>Zeros, infinities, NaNs, the subnormal and normal extremes and small integers, with both signs.</summary>
    private static List<double> Specials()
    {
        double[] values =
        [
            0.0, double.Epsilon, BitConverter.Int64BitsToDouble(0x000F_FFFF_FFFF_FFFF), BitConverter.Int64BitsToDouble(0x0010_0000_0000_0000),
            double.MaxValue, double.PositiveInfinity, double.NaN, 0.5, 1.0, 1.5, 2.0, 10.0, 1e-300, 1e300, 9007199254740991.0, 9007199254740992.0,
        ];
        return [.. values.SelectMany(static v => new[] { v, -v })];
    }

    /// <summary>The specials, then each value with its two neighbours and their negations.</summary>
    private static List<double> Around(params double[] values)
    {
        List<double> result = Specials();
        foreach (double value in values)
        {
            foreach (double v in new[] { System.Math.BitDecrement(value), value, System.Math.BitIncrement(value) })
            {
                result.Add(v);
                result.Add(-v);
            }
        }

        return result;
    }

    private static List<double> TrigBoundaries()
    {
        const double Pi = System.Math.PI;
        return Around(
            7.450580596923828125E-09, Pi / 4, Pi / 2, 3 * Pi / 4, Pi, 3 * Pi / 2, 2 * Pi, 100.0, 1e6, 1048576.0, 1e22,
            System.Math.ScaleB(1.0, 100), System.Math.ScaleB(1.0, 500), System.Math.ScaleB(1.0, 1023));
    }

    private static List<double> ExpBoundaries()
    {
        return Around(
            710.0, -746.0, 709.782712893384, -708.3964185322641, -745.1332191019411, 0.6931471805599453, 0.5 * Ln2By128Hi,
            1.5 * Ln2By128Hi, 1000.5 * Ln2By128Hi);
    }

    private static List<double> LogBoundaries()
    {
        static double Interval(ulong i)
        {
            return BitConverter.UInt64BitsToDouble(LogOffsetBits + (i << 45));
        }

        return Around(
            Interval(0), Interval(1), Interval(64), Interval(127), Interval(128), 1.0, 0.5, 2.0, 1.4142135623730951,
            System.Math.ScaleB(1.0, -1022), System.Math.ScaleB(1.0, -537), System.Math.ScaleB(1.0, -1074), System.Math.ScaleB(1.0, 1023));
    }

    private static List<(double X, double Y)> SpecialPairs()
    {
        double[] values = [0.0, double.Epsilon, double.MaxValue, double.PositiveInfinity, double.NaN, 0.5, 1.0, 2.0, 3.0];
        double[] signed = [.. values.SelectMany(static v => new[] { v, -v })];
        return [.. signed.SelectMany(x => signed.Select(y => (x, y)))];
    }

    private static List<(double X, double Y)> PowBoundaries()
    {
        List<(double X, double Y)> pairs = SpecialPairs();
        pairs.AddRange([(2, 1023), (2, 1024), (2, -1074), (2, -1075), (10, 308), (10, 309), (-8, 1.0 / 3), (-2, 9007199254740992.0)]);
        return pairs;
    }

    private static List<(double X, double Y)> Atan2Boundaries()
    {
        List<(double X, double Y)> pairs = SpecialPairs();
        for (int k = 0; k < 8; k++)
        {
            double ratio = ((2 * k) + 1) / 16.0;
            foreach (double r in new[] { System.Math.BitDecrement(ratio), ratio, System.Math.BitIncrement(ratio) })
            {
                pairs.Add((r, 1));
                pairs.Add((1, -r));
            }
        }

        // The tiny-ratio limit (2^-30) and the scaling limits of the ratio.
        double tiny = System.Math.ScaleB(1.0, -30);
        pairs.AddRange([(System.Math.BitDecrement(tiny), 1), (tiny, 1), (System.Math.BitIncrement(tiny), 1), (1e200, 3e200), (1e-200, -3e-200), (3e200, -1e200)]);
        return pairs;
    }

    /// <summary>SplitMix64.</summary>
    private sealed class Sequence(ulong seed)
    {
        private ulong _state = seed;

        public ulong Next()
        {
            _state += 0x9E3779B97F4A7C15;
            ulong z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }

        public ulong Below(ulong bound)
        {
            return Next() % bound;
        }

        /// <summary>A value spread evenly over [low, high).</summary>
        public double Between(double low, double high)
        {
            double unit = (Next() >> 11) * (1.0 / 9007199254740992.0);
            return low + (unit * (high - low));
        }

        /// <summary>Any bit pattern, NaNs included.</summary>
        public double AnyBits()
        {
            return BitConverter.UInt64BitsToDouble(Next());
        }

        /// <summary>The value or one of its two bit-pattern neighbours.</summary>
        public double Near(double value)
        {
            return BitConverter.UInt64BitsToDouble(BitConverter.DoubleToUInt64Bits(value) + Below(3) - 1);
        }

        public double Sign(double value)
        {
            return Below(2) == 0 ? value : -value;
        }
    }
}
