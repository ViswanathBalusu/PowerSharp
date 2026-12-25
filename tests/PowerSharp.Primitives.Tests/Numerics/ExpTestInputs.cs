// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// Input generators of the exponential, logarithm and power tests: random mixes, edge lists and the golden inputs
/// (T04.02.02). Every generator is built from <see cref="SplitMix64"/> and IEEE basic operations (and
/// <see cref="DeterministicMath.Log"/> itself), so the golden inputs are the same on every platform.
/// </summary>
internal static class ExpTestInputs
{
    /// <summary>The largest x with a finite e^x.</summary>
    internal const double ExpOverflowThreshold = 709.782712893384;

    /// <summary>The smallest x with a normal e^x (about -708.40).</summary>
    internal const double ExpNormalThreshold = -708.3964185322641;

    /// <summary>The smallest x whose e^x rounds to a non-zero subnormal (about -745.13).</summary>
    internal const double ExpUnderflowThreshold = -745.1332191019411;

    /// <summary>The bit pattern of the start of the reduced range of the logarithm (DeterministicMath.LogOffsetBits).</summary>
    private const ulong LogOffset = 0x3FE6900000000000UL;

    /// <summary>Returns a random argument of Exp; <paramref name="index"/> selects one of eight distributions.</summary>
    internal static double RandomExpArgument(SplitMix64 rng, long index)
    {
        switch (index & 7)
        {
            case 0:
                return -750.0 + (rng.NextUnit() * 1465.0);
            case 1:
                return rng.NextSigned();
            case 2:
                // Subnormal results.
                return ExpUnderflowThreshold - 0.01 + (rng.NextUnit() * 37.0);
            case 3:
                return rng.NextSigned() * 20.0;
            case 4:
                {
                    // Small arguments down to 2^-60.
                    double v = Math.ScaleB(1.0 + rng.NextUnit(), -rng.NextInt(61));
                    return rng.NextBool() ? v : -v;
                }

            case 5:
                {
                    // Near the reduction nodes k ln2/128 (r close to 0 and to +-ln2/256).
                    double node = (rng.NextInt(262_144) - 137_000) * 0.0054152123481245725;
                    if (rng.NextBool())
                    {
                        node += 0.0027076061740622862;
                    }

                    // The bits below those of zero are NaN and not a number close to it.
                    int steps = rng.NextInt(9) - 4;
                    return node == 0.0 ? steps * double.Epsilon : BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(node) + steps);
                }

            case 6:
                // Near the overflow threshold.
                return ExpOverflowThreshold - (rng.NextUnit() * 2.0);
            default:
                {
                    // Any finite double (most overflow or underflow).
                    ulong bits = rng.Next();
                    double v = BitConverter.UInt64BitsToDouble(bits & 0x7FEFFFFFFFFFFFFFUL);
                    return (bits >> 63) == 0 ? v : -v;
                }
        }
    }

    /// <summary>Returns a random positive finite argument of Log; <paramref name="index"/> selects one of eight distributions.</summary>
    internal static double RandomLogArgument(SplitMix64 rng, long index)
    {
        double x;
        switch (index & 7)
        {
            case 0:
                // Any positive finite double, including subnormals.
                x = BitConverter.UInt64BitsToDouble(rng.Next() & 0x7FEFFFFFFFFFFFFFUL);
                break;
            case 1:
                x = rng.NextUnit();
                break;
            case 2:
                // Near 1, both sides, distances 2^-53 .. 1.
                x = 1.0 + (rng.NextSigned() * Math.ScaleB(1.0, -rng.NextInt(54)));
                break;
            case 3:
                x = 0.5 + (rng.NextUnit() * 1.5);
                break;
            case 4:
                {
                    // Near the interval boundaries of the reduction, at random scales.
                    ulong boundary = LogOffset + ((ulong)rng.NextInt(129) << 45);
                    ulong bits = boundary + (ulong)(long)(rng.NextInt(9) - 4);
                    x = Math.ScaleB(BitConverter.UInt64BitsToDouble(bits), rng.NextInt(200) - 100);
                    break;
                }

            case 5:
                // Subnormals.
                x = BitConverter.UInt64BitsToDouble(rng.Next() & 0x000FFFFFFFFFFFFFUL);
                break;
            case 6:
                x = Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(2046) - 1022);
                break;
            default:
                // Within a few ULPs of 1.
                x = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1.0) + rng.NextInt(2001) - 1000);
                break;
        }

        return x > 0.0 ? x : 0.75;
    }

    /// <summary>
    /// Returns a random pair (x, y) of finite values with x not zero or one; <paramref name="index"/> selects one of
    /// eight distributions. Most results are finite; the last distribution overflows and underflows often.
    /// </summary>
    internal static (double X, double Y) RandomPowPair(SplitMix64 rng, long index)
    {
        double x;
        double y;
        switch (index & 7)
        {
            case 0:
                // Any positive base with a result in range: y = t / log x, t in [-745, 709].
                x = BitConverter.UInt64BitsToDouble(rng.Next() & 0x7FEFFFFFFFFFFFFFUL);
                if (x == 0.0 || x == 1.0)
                {
                    x = 3.0;
                }

                y = (-745.0 + (rng.NextUnit() * 1454.0)) / DeterministicMath.Log(x);
                break;
            case 1:
                // The sRGB and CIELAB exponents on [0, 1].
                x = rng.NextUnit();
                y = rng.NextInt(3) switch
                {
                    0 => 2.4,
                    1 => 1.0 / 2.4,
                    _ => 1.0 / 3.0,
                };
                break;
            case 2:
                // Near 1 with large exponents.
                x = 1.0 + (rng.NextSigned() * Math.ScaleB(1.0, -rng.NextInt(52)));
                y = (-745.0 + (rng.NextUnit() * 1454.0)) / DeterministicMath.Log(x == 1.0 ? 1.5 : x);
                break;
            case 3:
                x = rng.NextUnit() * 20.0;
                y = rng.NextSigned() * 20.0;
                break;
            case 4:
                {
                    // Negative bases with integer exponents.
                    x = -(rng.NextUnit() * 10.0);
                    y = rng.NextInt(601) - 300;
                    break;
                }

            case 5:
                // Subnormal to huge bases with small exponents.
                x = Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(2098) - 1074);
                y = rng.NextSigned() * 3.0;
                break;
            case 6:
                x = rng.NextUnit() * 2.0;
                y = rng.NextSigned() * 1000.0;
                break;
            default:
                {
                    // Any finite pair (over- and underflow are frequent).
                    ulong bx = rng.Next();
                    ulong by = rng.Next();
                    x = BitConverter.UInt64BitsToDouble(bx & 0x7FEFFFFFFFFFFFFFUL);
                    y = BitConverter.UInt64BitsToDouble(by & 0x7FEFFFFFFFFFFFFFUL);
                    if ((by >> 63) != 0)
                    {
                        y = -y;
                    }

                    break;
                }
        }

        if (x == 0.0 || x == 1.0 || x == -1.0)
        {
            x = 0.75;
        }

        if (y == 0.0)
        {
            y = x < 0.0 ? 1.0 : 0.5;
        }

        return (x, y);
    }

    /// <summary>The edge arguments of Exp: more than 10,000 finite values.</summary>
    internal static List<double> EdgeExpArguments()
    {
        List<double> list = [];
        void AddWithNeighbors(double v)
        {
            for (int d = -3; d <= 3; d++)
            {
                list.Add(BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v) + d));
            }
        }

        // Signed powers of two from 2^-1074 to 2^9 (beyond that the result overflows or underflows).
        for (int e = -1074; e <= 9; e++)
        {
            double p = Math.ScaleB(1.0, e);
            list.Add(p);
            list.Add(-p);
            list.Add(Math.BitIncrement(p));
            list.Add(-Math.BitIncrement(p));
        }

        // The thresholds of overflow, of normal results and of underflow, and the direct-answer bounds.
        foreach (double t in new[] { ExpOverflowThreshold, ExpNormalThreshold, ExpUnderflowThreshold, 710.0, -746.0, 709.0, -708.0, -745.0 })
        {
            AddWithNeighbors(t);
        }

        // Every reduction node k ln2/128 and midpoint between nodes, for k in a wide range, with neighbors.
        for (int k = -1500; k <= 1500; k++)
        {
            AddWithNeighbors(k * 0.0054152123481245725);
            AddWithNeighbors((k + 0.5) * 0.0054152123481245725);
        }

        // Integer multiples of ln 2 (results that are powers of two) and integers.
        for (int k = -1074; k <= 1023; k += 7)
        {
            AddWithNeighbors(k * 0.6931471805599453);
        }

        for (int k = -745; k <= 709; k++)
        {
            list.Add(k);
        }

        list.RemoveAll(v => !double.IsFinite(v));
        return list;
    }

    /// <summary>The edge arguments of Log: more than 10,000 positive finite values.</summary>
    internal static List<double> EdgeLogArguments()
    {
        List<double> list = [];

        // Powers of two with neighbors over the whole range, subnormals included.
        for (int e = -1074; e <= 1023; e++)
        {
            double p = Math.ScaleB(1.0, e);
            list.Add(p);
            list.Add(Math.BitIncrement(p));
            if (e > -1074)
            {
                list.Add(Math.BitDecrement(p));
            }
        }

        list.Add(double.MaxValue);
        list.Add(double.Epsilon);
        list.Add(Math.BitDecrement(2.2250738585072014E-308));

        // The neighbors of 1 out to 2,000 ULPs on each side.
        long one = BitConverter.DoubleToInt64Bits(1.0);
        for (int d = -2000; d <= 2000; d++)
        {
            list.Add(BitConverter.Int64BitsToDouble(one + d));
        }

        // The boundaries of every reduction interval, with neighbors, at three scales.
        foreach (int scale in new[] { 0, -1060, 1000 })
        {
            for (int i = 0; i <= 128; i++)
            {
                ulong boundary = LogOffset + ((ulong)i << 45);
                for (int d = -3; d <= 3; d++)
                {
                    list.Add(Math.ScaleB(BitConverter.UInt64BitsToDouble(boundary + (ulong)(long)d), scale));
                }
            }
        }

        // e and its powers, integers.
        for (int k = 1; k <= 2000; k++)
        {
            list.Add(k);
            list.Add(1.0 / k);
        }

        list.RemoveAll(v => !(v > 0.0) || !double.IsFinite(v));
        return list;
    }

    /// <summary>The edge pairs (x, y) of Pow: finite non-trivial pairs, at least 10,000.</summary>
    internal static List<(double X, double Y)> EdgePowPairs()
    {
        List<(double X, double Y)> pairs = [];
        double[] bases =
        [
            0.5, 2.0, 0.1, 10.0, 3.0, 1e-300, 1e300, double.Epsilon, 2.2250738585072014E-308, double.MaxValue,
            Math.BitIncrement(1.0), Math.BitDecrement(1.0), 1.0 + 1e-9, 1.0 - 1e-9, 0.04045, 0.0031308, 0.008856,
            0.9999, 1.0001, 7.0, 0.3, 255.0, 1.0 / 255.0, 1.5, 0.75,
        ];
        double[] exponents =
        [
            2.4, 1.0 / 2.4, 1.0 / 3.0, 3.0, 0.5, -0.5, 2.0, -2.0, 1.0, -1.0, 0.25, 1e-10, -1e-10, 100.0, -100.0,
            1023.0, -1074.0, 1e10, -1e10, 1e300, -1e300, double.Epsilon, 52.5, 1e-300, 4.5, -3.0,
        ];
        foreach (double x in bases)
        {
            foreach (double y in exponents)
            {
                pairs.Add((x, y));
                pairs.Add((x, Math.BitIncrement(y)));
                pairs.Add((x, Math.BitDecrement(y)));
                pairs.Add((-x, y));
            }
        }

        // Integer powers of small integers, many with exact results, and of negative bases.
        for (int b = 2; b <= 40; b++)
        {
            for (int n = -60; n <= 60; n++)
            {
                pairs.Add((b, n));
                pairs.Add((-b, n));
                pairs.Add((1.0 / b, n));
            }
        }

        // Powers of two: results at the overflow and underflow thresholds.
        foreach (double y in new[] { 1023.0, 1023.9999999999999, 1024.0, -1022.0, -1074.0, -1074.5, -1075.0, -1075.5, -1073.5 })
        {
            pairs.Add((2.0, y));
            pairs.Add((-2.0, y));
            pairs.Add((0.5, -y));
        }

        // Dense grid of x^2.4 near the sRGB decode threshold and of x^(1/2.4) near the encode threshold.
        for (int i = -500; i <= 500; i++)
        {
            pairs.Add((((0.04045 + 0.055) / 1.055) + (i * 1e-9), 2.4));
            pairs.Add((0.0031308 + (i * 1e-10), 1.0 / 2.4));
            pairs.Add((0.008856 + (i * 1e-10), 1.0 / 3.0));
        }

        pairs.RemoveAll(p => p.X == 0.0 || p.X == 1.0 || p.X == -1.0 || p.Y == 0.0 || !double.IsFinite(p.X) || !double.IsFinite(p.Y)
            || (p.X < 0.0 && DeterministicMath.IntegerKind(p.Y) == DeterministicMath.NotInteger));
        return pairs;
    }

    /// <summary>The curated arguments of the golden-bits test of Exp and Log (non-positive and non-finite ones included).</summary>
    internal static double[] GoldenArguments()
    {
        List<double> list =
        [
            0.0,
            -0.0,
            double.Epsilon,
            2.2250738585072014E-308,
            1e-300,
            1e-20,
            1.1102230246251565E-16,
            1e-10,
            1e-5,
            0.001,
            0.0027076061740622862,
            0.0054152123481245725,
            0.1,
            0.25,
            0.5,
            0.6931471805599453,
            0.7,
            0.9999999999999999,
            1.0,
            1.0000000000000002,
            1.5,
            2.0,
            2.718281828459045,
            3.0,
            10.0,
            100.0,
            255.0,
            700.0,
            708.0,
            ExpOverflowThreshold,
            709.7827128933841,
            710.0,
            746.0,
            1e10,
            1e100,
            1e300,
            double.MaxValue,
            double.PositiveInfinity,
            double.NegativeInfinity,
            double.NaN,
        ];
        int count = list.Count;
        for (int i = 0; i < count; i++)
        {
            double v = list[i];
            if (double.IsFinite(v) && v > 0.0)
            {
                list.Add(-v);
            }
        }

        list.Add(ExpNormalThreshold);
        list.Add(ExpUnderflowThreshold);
        list.Add(-745.2);
        SplitMix64 rng = new(0x504F5745525F4558UL);
        for (int i = 0; i < 64; i++)
        {
            list.Add(RandomExpArgument(rng, i));
            list.Add(RandomLogArgument(rng, i));
        }

        return [.. list];
    }

    /// <summary>
    /// Computes the SHA-256 (upper-case hex) of the little-endian bit patterns of Exp of 100,000 arguments, Log of
    /// 100,000 arguments and Pow of 100,000 pairs, all from fixed SplitMix64 seeds.
    /// </summary>
    internal static string ComputeResultHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[8];
        void Append(double value)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer, BitConverter.DoubleToUInt64Bits(value));
            hash.AppendData(buffer);
        }

        SplitMix64 expRng = new(0x4558505F48415348UL);
        for (int i = 0; i < 100_000; i++)
        {
            Append(DeterministicMath.Exp(RandomExpArgument(expRng, i)));
        }

        SplitMix64 logRng = new(0x4C4F475F48415348UL);
        for (int i = 0; i < 100_000; i++)
        {
            Append(DeterministicMath.Log(RandomLogArgument(logRng, i)));
        }

        SplitMix64 powRng = new(0x504F575F48415348UL);
        for (int i = 0; i < 100_000; i++)
        {
            (double x, double y) = RandomPowPair(powRng, i);
            Append(DeterministicMath.Pow(x, y));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>The curated pairs (x, y) of the golden-bits test of Pow, including every special-value combination.</summary>
    internal static (double X, double Y)[] GoldenPairs()
    {
        double[] specials =
        [
            0.0, -0.0, 1.0, -1.0, 0.5, -0.5, 2.0, -2.0, 3.0, -3.0, 2.5, -2.5, 1e300, -1e300,
            double.PositiveInfinity, double.NegativeInfinity, double.NaN,
        ];
        List<(double X, double Y)> list = [];
        foreach (double x in specials)
        {
            foreach (double y in specials)
            {
                list.Add((x, y));
            }
        }

        list.Add((0.5, 2.4));
        list.Add((0.04045, 2.4));
        list.Add((0.0031308, 1.0 / 2.4));
        list.Add((0.008856, 1.0 / 3.0));
        list.Add((2.0, 1023.0));
        list.Add((2.0, 1024.0));
        list.Add((2.0, -1074.0));
        list.Add((2.0, -1075.0));
        list.Add((10.0, 308.0));
        list.Add((10.0, -323.0));
        list.Add((1.0000000000000002, 1e17));
        list.Add((0.9999999999999999, -1e17));
        list.Add((-8.0, 1.0 / 3.0));
        list.Add((-2.0, 3.0));
        list.Add((-2.0, -3.0));
        list.Add((double.Epsilon, 0.5));
        list.Add((double.MaxValue, 0.5));
        SplitMix64 rng = new(0x504F5745525F5057UL);
        for (int i = 0; i < 64; i++)
        {
            list.Add(RandomPowPair(rng, i));
        }

        return [.. list];
    }
}
