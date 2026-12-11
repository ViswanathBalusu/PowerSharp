// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// Golden-bits tests of the deterministic trigonometric functions: a fixed table of inputs with the expected bit
/// pattern of every result, and a hash over 500,000 results (T04.02.01, FR-CORE-110, TR-CORE-007). Any platform,
/// runtime or compiler difference in a single bit fails them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-110")]
[Requirement("TR-CORE-007")]
public sealed class DeterministicTrigGoldenTests
{
    [TestMethod]
    public void GoldenTable_Unary_MatchesTheCommittedBitPatterns()
    {
        double[] arguments = TrigTestInputs.GoldenArguments();
        Assert.AreEqual(DeterministicTrigGoldenData.Unary.Length, arguments.Length, "the golden argument list changed; regenerate the table");
        for (int i = 0; i < arguments.Length; i++)
        {
            (ulong x, ulong sinBits, ulong cosBits, ulong tanBits, ulong atanBits) = DeterministicTrigGoldenData.Unary[i];
            double argument = arguments[i];
            Assert.AreEqual(x, BitConverter.DoubleToUInt64Bits(argument), $"row {i}: input");
            (double sin, double cos) = DeterministicMath.SinCos(argument);
            AssertBits(sinBits, sin, "sin", argument);
            AssertBits(cosBits, cos, "cos", argument);
            AssertBits(tanBits, DeterministicMath.Tan(argument), "tan", argument);
            AssertBits(atanBits, DeterministicMath.Atan(argument), "atan", argument);
        }
    }

    [TestMethod]
    public void GoldenTable_Atan2_MatchesTheCommittedBitPatterns()
    {
        (double Y, double X)[] pairs = TrigTestInputs.GoldenPairs();
        Assert.AreEqual(DeterministicTrigGoldenData.Binary.Length, pairs.Length, "the golden pair list changed; regenerate the table");
        for (int i = 0; i < pairs.Length; i++)
        {
            (ulong y, ulong x, ulong atan2Bits) = DeterministicTrigGoldenData.Binary[i];
            Assert.AreEqual(y, BitConverter.DoubleToUInt64Bits(pairs[i].Y), $"row {i}: y");
            Assert.AreEqual(x, BitConverter.DoubleToUInt64Bits(pairs[i].X), $"row {i}: x");
            AssertBits(atan2Bits, DeterministicMath.Atan2(pairs[i].Y, pairs[i].X), "atan2", pairs[i].Y);
        }
    }

    [TestMethod]
    public void ResultHash_OverFiveHundredThousandResults_MatchesTheGoldenHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[8];
        void Append(double value)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer, BitConverter.DoubleToUInt64Bits(value));
            hash.AppendData(buffer);
        }

        SplitMix64 rng = new(0x5452475F48415348UL);
        for (int i = 0; i < 100_000; i++)
        {
            double x = TrigTestInputs.RandomArgument(rng, i);
            (double sin, double cos) = DeterministicMath.SinCos(x);
            Append(sin);
            Append(cos);
            Append(DeterministicMath.Tan(x));
            Append(DeterministicMath.Atan(x));
        }

        SplitMix64 pairRng = new(0x4154414E325F4841UL);
        for (int i = 0; i < 100_000; i++)
        {
            (double y, double x) = TrigTestInputs.RandomPair(pairRng, i);
            Append(DeterministicMath.Atan2(y, x));
        }

        Assert.AreEqual(DeterministicTrigGoldenData.HashHex, Convert.ToHexString(hash.GetHashAndReset()));
    }

    private static void AssertBits(ulong expected, double actual, string function, double argument)
    {
        ulong actualBits = BitConverter.DoubleToUInt64Bits(actual);
        Assert.AreEqual(
            expected,
            actualBits,
            string.Create(CultureInfo.InvariantCulture, $"{function}({argument:R}): expected {expected:X16}, actual {actualBits:X16} ({actual:R})"));
    }
}
