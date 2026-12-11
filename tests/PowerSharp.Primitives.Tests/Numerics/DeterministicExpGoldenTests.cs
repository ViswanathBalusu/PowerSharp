// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// Golden-bits tests of the deterministic exponential, logarithm and power: a fixed table of inputs with the expected
/// bit pattern of every result, and a hash over 300,000 results (T04.02.02, FR-CORE-110, TR-CORE-007). Any platform,
/// runtime or compiler difference in a single bit fails them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-110")]
[Requirement("TR-CORE-007")]
public sealed class DeterministicExpGoldenTests
{
    [TestMethod]
    public void GoldenTable_ExpAndLog_MatchTheCommittedBitPatterns()
    {
        double[] arguments = ExpTestInputs.GoldenArguments();
        Assert.AreEqual(DeterministicExpGoldenData.Unary.Length, arguments.Length, "the golden argument list changed; regenerate the table");
        for (int i = 0; i < arguments.Length; i++)
        {
            (ulong x, ulong expBits, ulong logBits) = DeterministicExpGoldenData.Unary[i];
            double argument = arguments[i];
            Assert.AreEqual(x, BitConverter.DoubleToUInt64Bits(argument), $"row {i}: input");
            AssertBits(expBits, DeterministicMath.Exp(argument), "exp", argument, 0.0);
            AssertBits(logBits, DeterministicMath.Log(argument), "log", argument, 0.0);
        }
    }

    [TestMethod]
    public void GoldenTable_Pow_MatchesTheCommittedBitPatterns()
    {
        (double X, double Y)[] pairs = ExpTestInputs.GoldenPairs();
        Assert.AreEqual(DeterministicExpGoldenData.Binary.Length, pairs.Length, "the golden pair list changed; regenerate the table");
        for (int i = 0; i < pairs.Length; i++)
        {
            (ulong x, ulong y, ulong powBits) = DeterministicExpGoldenData.Binary[i];
            Assert.AreEqual(x, BitConverter.DoubleToUInt64Bits(pairs[i].X), $"row {i}: x");
            Assert.AreEqual(y, BitConverter.DoubleToUInt64Bits(pairs[i].Y), $"row {i}: y");
            AssertBits(powBits, DeterministicMath.Pow(pairs[i].X, pairs[i].Y), "pow", pairs[i].X, pairs[i].Y);
        }
    }

    [TestMethod]
    public void ResultHash_OverThreeHundredThousandResults_MatchesTheGoldenHash()
    {
        Assert.AreEqual(DeterministicExpGoldenData.HashHex, ExpTestInputs.ComputeResultHash());
    }

    private static void AssertBits(ulong expected, double actual, string function, double x, double y)
    {
        ulong actualBits = BitConverter.DoubleToUInt64Bits(actual);
        Assert.AreEqual(
            expected,
            actualBits,
            string.Create(CultureInfo.InvariantCulture, $"{function}({x:R}, {y:R}): expected {expected:X16}, actual {actualBits:X16} ({actual:R})"));
    }
}
