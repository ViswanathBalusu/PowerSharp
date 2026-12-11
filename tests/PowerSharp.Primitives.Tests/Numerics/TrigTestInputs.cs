// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// SplitMix64: a tiny generator whose sequence is defined by its algorithm alone, so that golden inputs are the same
/// on every platform and runtime (unlike <see cref="Random"/>, whose sequence is an implementation detail).
/// </summary>
internal sealed class SplitMix64
{
    private ulong _state;

    internal SplitMix64(ulong seed)
    {
        _state = seed;
    }

    /// <summary>Returns the next 64 random bits.</summary>
    internal ulong Next()
    {
        _state += 0x9E3779B97F4A7C15UL;
        ulong z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Returns a uniform double in [0, 1) with 53 random bits.</summary>
    internal double NextUnit()
    {
        return (Next() >> 11) * (1.0 / 9007199254740992.0);
    }

    /// <summary>Returns a uniform double in (-1, 1).</summary>
    internal double NextSigned()
    {
        return (NextUnit() * 2.0) - 1.0;
    }

    /// <summary>Returns a uniform integer in [0, bound).</summary>
    internal int NextInt(int bound)
    {
        return (int)(Next() % (ulong)bound);
    }

    /// <summary>Returns true or false with equal probability.</summary>
    internal bool NextBool()
    {
        return (Next() & 1UL) == 0;
    }
}

/// <summary>Input generators of the trigonometry tests: random mixes, edge lists and the golden inputs (T04.02.01).</summary>
internal static class TrigTestInputs
{
    private const double HalfPi = 1.5707963267948966;

    /// <summary>Returns a random argument; <paramref name="index"/> selects one of eight distributions.</summary>
    internal static double RandomArgument(SplitMix64 rng, long index)
    {
        switch (index & 7)
        {
            case 0:
                return rng.NextSigned() * 2.0 * Math.PI;
            case 1:
                return rng.NextSigned() * 100.0;
            case 2:
                return rng.NextSigned() * 1e6;
            case 3:
                {
                    double v = Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(1054) - 30);
                    return rng.NextBool() ? v : -v;
                }

            case 4:
                {
                    long k = rng.NextInt(2000) + 1;
                    double v = k * HalfPi;
                    v = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v) + rng.NextInt(7) - 3);
                    return rng.NextBool() ? v : -v;
                }

            case 5:
                return rng.NextSigned() * 1.6;
            case 6:
                {
                    double v = (0.9 + rng.NextUnit()) * 1048576.0;
                    return rng.NextBool() ? v : -v;
                }

            default:
                {
                    // Any finite double, including subnormals and huge values.
                    ulong bits = rng.Next();
                    double v = BitConverter.UInt64BitsToDouble(bits & 0x7FEFFFFFFFFFFFFFUL);
                    return (bits >> 63) == 0 ? v : -v;
                }
        }
    }

    /// <summary>Returns a random pair of finite non-zero values (y, x); <paramref name="index"/> selects the distribution.</summary>
    internal static (double Y, double X) RandomPair(SplitMix64 rng, long index)
    {
        double y;
        double x;
        switch (index & 7)
        {
            case 0:
                y = rng.NextSigned();
                x = rng.NextSigned();
                break;
            case 1:
                y = SignedPower(rng, 100);
                x = SignedPower(rng, 100);
                break;
            case 2:
                x = rng.NextSigned() * 10.0;
                y = x * rng.NextUnit() * 0.2;
                break;
            case 3:
                y = SignedPower(rng, 1000);
                x = SignedPower(rng, 1000);
                break;
            case 4:
                {
                    // Ratio within a few ULPs of 1, of a multiple of 1/8 or of a power of two.
                    x = SignedPower(rng, 30);
                    double ratio = (1 + rng.NextInt(8)) * 0.125;
                    if (rng.NextBool())
                    {
                        ratio = Math.ScaleB(1.0, -rng.NextInt(40));
                    }

                    y = x * ratio;
                    y = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(y) + rng.NextInt(5) - 2);
                    break;
                }

            case 5:
                {
                    // Any finite double: ratios from 2^-2000 to 2^2000.
                    ulong bx = rng.Next();
                    ulong by = rng.Next();
                    x = BitConverter.UInt64BitsToDouble(bx & 0x7FEFFFFFFFFFFFFFUL);
                    y = BitConverter.UInt64BitsToDouble(by & 0x7FEFFFFFFFFFFFFFUL);
                    if ((bx >> 63) != 0)
                    {
                        x = -x;
                    }

                    if ((by >> 63) != 0)
                    {
                        y = -y;
                    }

                    break;
                }

            case 6:
                x = rng.NextSigned() * 10.0;
                y = (rng.NextSigned() * 10.0) * Math.ScaleB(1.0, -rng.NextInt(40));
                break;
            default:
                y = rng.NextSigned() * 4.0;
                x = rng.NextSigned() * 4.0;
                break;
        }

        if (y == 0.0)
        {
            y = 0.5;
        }

        if (x == 0.0)
        {
            x = -0.75;
        }

        return (y, x);
    }

    private static double SignedPower(SplitMix64 rng, int exponentRange)
    {
        double v = Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt((2 * exponentRange) + 1) - exponentRange);
        return rng.NextBool() ? v : -v;
    }

    /// <summary>The edge arguments of the trigonometric functions: more than 10,000 values.</summary>
    internal static List<double> EdgeArguments()
    {
        List<double> list = [];
        void AddWithNeighbors(double v)
        {
            list.Add(v);
            list.Add(Math.BitIncrement(v));
            list.Add(Math.BitDecrement(v));
        }

        // Powers of two over the whole range, with their neighbors and both signs.
        for (int e = -1074; e <= 1023; e++)
        {
            double p = Math.ScaleB(1.0, e);
            AddWithNeighbors(p);
            AddWithNeighbors(-p);
        }

        // Doubles nearest to multiples of pi/2, with neighbors.
        for (int k = 1; k <= 1500; k++)
        {
            AddWithNeighbors(k * HalfPi);
            AddWithNeighbors(-k * HalfPi);
        }

        // Doubles nearest to 2^j pi/2 (huge multiples of pi/2 reduce to small differences).
        for (int j = 0; j < 1000; j += 3)
        {
            double v = Math.ScaleB(HalfPi, j);
            AddWithNeighbors(v);
        }

        // The classic worst case of argument reduction: 6381956970095103 * 2^797 is within 2^-61 of a multiple of pi/2.
        double worst = 6381956970095103.0 * Math.ScaleB(1.0, 797);
        AddWithNeighbors(worst);
        AddWithNeighbors(-worst);

        // Boundaries of the reduction tiers and of the small-argument shortcut.
        double[] boundaries =
        [
            Math.PI / 4,
            0.7853981633974483,
            0.79,
            1.0,
            2.0,
            3.0,
            Math.PI,
            2 * Math.PI,
            1048576.0,
            1048575.9999999999,
            1048576.0 * HalfPi,
            9007199254740992.0,
            7.450580596923828125E-09,
            0.5,
            0.6,
            1.5,
            100.0,
            1e6,
            1e15,
            1e22,
            1e300,
            double.MaxValue,
            double.Epsilon,
        ];
        foreach (double b in boundaries)
        {
            AddWithNeighbors(b);
            AddWithNeighbors(-b);
        }

        list.RemoveAll(v => !double.IsFinite(v));
        return list;
    }

    /// <summary>The edge pairs (y, x) of the arc tangent: more than 10,000 pairs, no zeros and no non-finite values.</summary>
    internal static List<(double Y, double X)> EdgePairs()
    {
        List<(double Y, double X)> pairs = [];

        // Moderate exponents, all sign and neighbor combinations: ratios from 2^-120 to 2^120 (the reference is fast here).
        List<double> values = [];
        foreach (int e in new[] { -60, -53, -31, -30, -29, -10, -3, -1, 0, 1, 3, 10, 29, 30, 31, 53, 60 })
        {
            double p = Math.ScaleB(1.0, e);
            values.Add(p);
            values.Add(Math.BitIncrement(p));
            values.Add(Math.BitDecrement(p));
        }

        values.Add(1.5);
        values.Add(0.1);
        values.Add(3.0);
        values.Add(0.7);
        values.Add(0.3);
        AddAllCombinations(pairs, values);

        // The extremes of the range (the reference needs thousands of bits for these, so there are few).
        List<double> extremes = [];
        foreach (int e in new[] { -1074, -1022, -600, 600, 1023 })
        {
            double p = Math.ScaleB(1.0, e);
            extremes.Add(p);
            extremes.Add(Math.BitIncrement(p));
        }

        extremes.Add(double.MaxValue);
        extremes.Add(1.0);
        AddAllCombinations(pairs, extremes);

        // Ratios at the table nodes k/8 and just beside them, at three scales.
        foreach (double scale in new[] { 1.0, 1e-200, 1e200 })
        {
            for (int k = 1; k <= 8; k++)
            {
                double node = scale * (k * 0.125);
                for (int d = -4; d <= 4; d++)
                {
                    double y = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(node) + d);
                    pairs.Add((y, scale));
                    pairs.Add((-y, -scale));
                    pairs.Add((scale, y));
                    pairs.Add((-scale, y));
                }
            }
        }

        return pairs;
    }

    private static void AddAllCombinations(List<(double Y, double X)> pairs, List<double> values)
    {
        foreach (double a in values)
        {
            foreach (double b in values)
            {
                pairs.Add((a, b));
                pairs.Add((-a, b));
                pairs.Add((a, -b));
                pairs.Add((-a, -b));
            }
        }
    }
    /// <summary>The curated arguments of the golden-bits test (one per interesting region).</summary>
    internal static double[] GoldenArguments()
    {
        List<double> list =
        [
            0.0,
            -0.0,
            double.Epsilon,
            -double.Epsilon,
            2.2250738585072014E-308,
            1e-300,
            1e-20,
            7.450580596923828125E-09,
            1e-5,
            0.001,
            0.1,
            0.25,
            0.5,
            0.7853981633974483,
            0.8,
            1.0,
            1.5,
            1.5707963267948966,
            2.0,
            2.5,
            3.0,
            3.141592653589793,
            4.0,
            4.71238898038469,
            5.0,
            6.283185307179586,
            7.0,
            10.0,
            12.566370614359172,
            50.0,
            100.0,
            355.0,
            1000.0,
            12345.678,
            100000.0,
            1048575.0,
            1048576.0,
            1048577.0,
            3e6,
            1e8,
            4294967296.0,
            1e10,
            9007199254740992.0,
            1e15,
            1e16,
            1e22,
            1e100,
            1e200,
            1e300,
            6381956970095103.0 * Math.ScaleB(1.0, 797),
            double.MaxValue,
            double.PositiveInfinity,
            double.NegativeInfinity,
            double.NaN,
        ];
        int count = list.Count;
        for (int i = 0; i < count; i++)
        {
            double v = list[i];
            if (double.IsFinite(v) && v != 0.0 && v > 0.0)
            {
                list.Add(-v);
            }
        }

        SplitMix64 rng = new(0x504F5745525F5452UL);
        for (int i = 0; i < 80; i++)
        {
            list.Add(RandomArgument(rng, i));
        }

        return [.. list];
    }

    /// <summary>The curated pairs (y, x) of the golden-bits test, including every special-value combination.</summary>
    internal static (double Y, double X)[] GoldenPairs()
    {
        double[] specials = [0.0, -0.0, 1.0, -1.0, 2.5, -2.5, double.PositiveInfinity, double.NegativeInfinity, double.NaN];
        List<(double Y, double X)> list = [];
        foreach (double y in specials)
        {
            foreach (double x in specials)
            {
                list.Add((y, x));
            }
        }

        list.Add((1e-300, 1e300));
        list.Add((1e300, 1e-300));
        list.Add((1e-310, 3e-310));
        list.Add((3e-310, 1e-310));
        list.Add((0.1, 0.3));
        list.Add((0.3, 0.1));
        list.Add((-0.3, -0.1));
        list.Add((1.0, 8.0));
        list.Add((3.0, 8.0));
        list.Add((1e-9, 1.0));
        list.Add((0.9999999999999999, 1.0));
        SplitMix64 rng = new(0x504F5745525F4154UL);
        for (int i = 0; i < 64; i++)
        {
            list.Add(RandomPair(rng, i));
        }

        return [.. list];
    }
}
