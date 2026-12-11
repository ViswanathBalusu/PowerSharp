// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Tests of <see cref="FormulaOperators"/> (T09.03.03, FR-SHP-102 to FR-SHP-117, FR-SHP-118, TR-SHP-002): typical values and every
/// edge case of spec 09 section 6.5 for each of the 17 operators, the exact quarter turns, the absence of negative zeros and of
/// exceptions, and the agreement of the deterministic trigonometry with the platform functions.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-102")]
[Requirement("FR-SHP-103")]
[Requirement("FR-SHP-104")]
[Requirement("FR-SHP-105")]
[Requirement("FR-SHP-106")]
[Requirement("FR-SHP-107")]
[Requirement("FR-SHP-108")]
[Requirement("FR-SHP-109")]
[Requirement("FR-SHP-110")]
[Requirement("FR-SHP-111")]
[Requirement("FR-SHP-112")]
[Requirement("FR-SHP-113")]
[Requirement("FR-SHP-114")]
[Requirement("FR-SHP-115")]
[Requirement("FR-SHP-116")]
[Requirement("FR-SHP-117")]
[Requirement("FR-SHP-118")]
[Requirement("TR-SHP-002")]
public sealed class FormulaOperatorTests
{
    private const double QuarterTurn = 5_400_000.0;

    private static readonly double[] s_operandSamples =
    [
        -5_400_000.0, -100.0, -2.0, -1.0, -0.5, -0.0, 0.0, 0.5, 1.0, 2.0, 3.0, 100.0, 5_400_000.0, 10_800_000.0, 1_099_511_627_776.0,
    ];

    private static void AreClose(double expected, double actual, double relative = 1e-12)
    {
        double tolerance = Math.Max(Math.Abs(expected) * relative, 1e-9);
        Assert.IsTrue(
            Math.Abs(expected - actual) <= tolerance,
            string.Create(CultureInfo.InvariantCulture, $"Expected {expected:R} but was {actual:R}."));
    }

    private static void IsPositiveZero(double actual)
    {
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(actual), string.Create(CultureInfo.InvariantCulture, $"Expected +0 but was {actual:R}."));
    }

    // ---- */ ----

    [TestMethod]
    [DataRow(10.0, 3.0, 4.0, 7.5)]
    [DataRow(-5.0, 2.0, 4.0, -2.5)]
    [DataRow(21_600_000.0, 1.0, 3.0, 7_200_000.0)]
    [DataRow(1.0, 1.0, 3.0, 1.0 / 3.0)]
    [DataRow(0.0, 7.0, 7.0, 0.0)]
    public void MultiplyDivide_ComputesXTimesYOverZ(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.MultiplyDivide(x, y, z));
    }

    [TestMethod]
    public void MultiplyDivide_DivisionByZeroGivesZero_AndNeverNegativeZero()
    {
        IsPositiveZero(FormulaOperators.MultiplyDivide(10.0, 3.0, 0.0));
        IsPositiveZero(FormulaOperators.MultiplyDivide(-10.0, 3.0, -0.0));
        IsPositiveZero(FormulaOperators.MultiplyDivide(0.0, -1.0, 1.0));
        IsPositiveZero(FormulaOperators.MultiplyDivide(double.PositiveInfinity, 3.0, 0.0));
    }

    [TestMethod]
    public void MultiplyDivide_MultipliesBeforeItDivides()
    {
        // 2^40 * 2^40 does not fit a long, and 2^80 / 2^40 is exact in a double.
        double big = 1_099_511_627_776.0;
        Assert.AreEqual(big, FormulaOperators.MultiplyDivide(big, big, big));
    }

    // ---- +- ----

    [TestMethod]
    [DataRow(1.0, 2.0, 3.0, 0.0)]
    [DataRow(0.5, 0.25, 0.125, 0.625)]
    [DataRow(0.0, 0.0, 7.0, -7.0)]
    [DataRow(-4.0, -4.0, -8.0, 0.0)]
    public void AddSubtract_ComputesXPlusYMinusZ(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.AddSubtract(x, y, z));
    }

    [TestMethod]
    public void AddSubtract_ResultOfZero_IsPositiveZero()
    {
        IsPositiveZero(FormulaOperators.AddSubtract(-0.0, -0.0, -0.0));
        IsPositiveZero(FormulaOperators.AddSubtract(0.0, 0.0, 0.0));
    }

    // ---- +/ ----

    [TestMethod]
    [DataRow(3.0, 5.0, 4.0, 2.0)]
    [DataRow(-3.0, 1.0, 4.0, -0.5)]
    [DataRow(1.0, 0.0, 3.0, 1.0 / 3.0)]
    public void AddDivide_ComputesXPlusYOverZ(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.AddDivide(x, y, z));
    }

    [TestMethod]
    public void AddDivide_DivisionByZeroGivesZero()
    {
        IsPositiveZero(FormulaOperators.AddDivide(3.0, 5.0, 0.0));
        IsPositiveZero(FormulaOperators.AddDivide(3.0, 5.0, -0.0));
        IsPositiveZero(FormulaOperators.AddDivide(0.0, 0.0, 0.0));
    }

    // ---- ?: ----

    [TestMethod]
    [DataRow(1.0, 10.0, 20.0, 10.0)]
    [DataRow(0.000001, 10.0, 20.0, 10.0)]
    [DataRow(0.0, 10.0, 20.0, 20.0)]
    [DataRow(-0.0, 10.0, 20.0, 20.0)]
    [DataRow(-1.0, 10.0, 20.0, 20.0)]
    public void IfElse_SelectsYOnlyWhenXIsAboveZero(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.IfElse(x, y, z));
    }

    [TestMethod]
    public void IfElse_NaNConditionSelectsThirdOperand()
    {
        Assert.AreEqual(20.0, FormulaOperators.IfElse(double.NaN, 10.0, 20.0));
    }

    [TestMethod]
    public void IfElse_OnlyTheSelectedOperandIsReturned()
    {
        Assert.AreEqual(-3.0, FormulaOperators.IfElse(5.0, -3.0, 9.0));
        IsPositiveZero(FormulaOperators.IfElse(5.0, -0.0, 9.0));
    }

    // ---- abs ----

    [TestMethod]
    [DataRow(-3.5, 3.5)]
    [DataRow(3.5, 3.5)]
    [DataRow(0.0, 0.0)]
    [DataRow(-1_099_511_627_776.0, 1_099_511_627_776.0)]
    public void Absolute_ReturnsTheMagnitude(double x, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.Absolute(x));
    }

    [TestMethod]
    public void Absolute_NegativeZero_IsPositiveZero()
    {
        IsPositiveZero(FormulaOperators.Absolute(-0.0));
    }

    // ---- at2 ----

    [TestMethod]
    [DataRow(1.0, 0.0, 0.0)]
    [DataRow(0.0, 1.0, 5_400_000.0)]
    [DataRow(-1.0, 0.0, 10_800_000.0)]
    [DataRow(0.0, -1.0, -5_400_000.0)]
    [DataRow(5.0, 0.0, 0.0)]
    [DataRow(0.0, 7.0, 5_400_000.0)]
    [DataRow(-5.0, 0.0, 10_800_000.0)]
    [DataRow(0.0, -7.0, -5_400_000.0)]
    public void ArcTan2_PointsOnAnAxisGiveTheExactAngleOfTheAxis(double x, double y, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.ArcTan2(x, y));
    }

    [TestMethod]
    [DataRow(1.0, 1.0, 2_700_000.0)]
    [DataRow(-1.0, 1.0, 8_100_000.0)]
    [DataRow(-1.0, -1.0, -8_100_000.0)]
    [DataRow(1.0, -1.0, -2_700_000.0)]
    [DataRow(1.7320508075688772, 1.0, 1_800_000.0)]
    [DataRow(1.0, 1.7320508075688772, 3_600_000.0)]
    [DataRow(-1.7320508075688772, 1.0, 9_000_000.0)]
    [DataRow(100.0, -100.0, -2_700_000.0)]
    public void ArcTan2_GivesTheAngleOfTheDirectionIn60000thsOfADegree(double x, double y, double expected)
    {
        AreClose(expected, FormulaOperators.ArcTan2(x, y), 1e-13);
    }

    [TestMethod]
    public void ArcTan2_BothZero_IsPositiveZero()
    {
        IsPositiveZero(FormulaOperators.ArcTan2(0.0, 0.0));
        IsPositiveZero(FormulaOperators.ArcTan2(-0.0, -0.0));
        IsPositiveZero(FormulaOperators.ArcTan2(0.0, -0.0));
    }

    [TestMethod]
    public void ArcTan2_NegativeAxisIsHalfATurnWhateverTheSignOfAZeroY()
    {
        Assert.AreEqual(10_800_000.0, FormulaOperators.ArcTan2(-1.0, 0.0));
        Assert.AreEqual(10_800_000.0, FormulaOperators.ArcTan2(-1.0, -0.0));
    }

    [TestMethod]
    public void ArcTan2_RangeIsTheHalfOpenInterval_MinusHalfTurnToHalfTurn()
    {
        for (int degrees = -359; degrees <= 360; degrees += 7)
        {
            double radians = degrees * Math.PI / 180.0;
            double angle = FormulaOperators.ArcTan2(Math.Cos(radians), Math.Sin(radians));
            Assert.IsGreaterThan(-10_800_000.0, angle);
            Assert.IsLessThanOrEqualTo(10_800_000.0, angle);
        }
    }

    [TestMethod]
    public void ArcTan2_SmallAndLargeMagnitudesKeepTheirDirection()
    {
        AreClose(2_700_000.0, FormulaOperators.ArcTan2(1e-300, 1e-300), 1e-13);
        AreClose(2_700_000.0, FormulaOperators.ArcTan2(1e300, 1e300), 1e-13);
        AreClose(0.0, FormulaOperators.ArcTan2(1e300, 1e-300));
    }

    // ---- cat2 ----

    [TestMethod]
    [DataRow(100.0, 3.0, 4.0, 60.0)]
    [DataRow(100.0, -3.0, 4.0, -60.0)]
    [DataRow(-100.0, 3.0, 4.0, -60.0)]
    [DataRow(100.0, 5.0, 0.0, 100.0)]
    [DataRow(100.0, -5.0, 0.0, -100.0)]
    [DataRow(100.0, 0.0, 5.0, 0.0)]
    [DataRow(100.0, 0.0, -5.0, 0.0)]
    public void CosArcTan2_ComputesXTimesTheCosineOfTheDirection(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.CosArcTan2(x, y, z));
    }

    [TestMethod]
    public void CosArcTan2_DiagonalIsXTimesCos45()
    {
        AreClose(100.0 * Math.Cos(Math.PI / 4.0), FormulaOperators.CosArcTan2(100.0, 1.0, 1.0));
    }

    [TestMethod]
    public void CosArcTan2_BothDirectionOperandsZeroGivesX()
    {
        Assert.AreEqual(100.0, FormulaOperators.CosArcTan2(100.0, 0.0, 0.0));
        Assert.AreEqual(-100.0, FormulaOperators.CosArcTan2(-100.0, -0.0, -0.0));
        Assert.AreEqual(0.0, FormulaOperators.CosArcTan2(0.0, 0.0, 0.0));
    }

    [TestMethod]
    public void CosArcTan2_NeverOverflowsOrUnderflowsInTheDirection()
    {
        AreClose(60.0, FormulaOperators.CosArcTan2(100.0, 3e200, 4e200));
        AreClose(60.0, FormulaOperators.CosArcTan2(100.0, 3e-200, 4e-200));
    }

    // ---- cos ----

    [TestMethod]
    [DataRow(100.0, 0.0, 100.0)]
    [DataRow(100.0, 5_400_000.0, 0.0)]
    [DataRow(100.0, 10_800_000.0, -100.0)]
    [DataRow(100.0, 16_200_000.0, 0.0)]
    [DataRow(100.0, 21_600_000.0, 100.0)]
    [DataRow(100.0, -5_400_000.0, 0.0)]
    [DataRow(100.0, -10_800_000.0, -100.0)]
    [DataRow(100.0, -16_200_000.0, 0.0)]
    [DataRow(100.0, 5_400_000.0 * 1_000_001.0, 0.0)]
    [DataRow(100.0, 5_400_000.0 * 1_000_002.0, -100.0)]
    [DataRow(-100.0, 10_800_000.0, 100.0)]
    public void Cosine_QuarterTurnsAreExact(double x, double angle, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.Cosine(x, angle));
    }

    [TestMethod]
    public void Cosine_ExactZerosAreNeverNegative()
    {
        IsPositiveZero(FormulaOperators.Cosine(-100.0, 5_400_000.0));
        IsPositiveZero(FormulaOperators.Cosine(-100.0, 16_200_000.0));
    }

    [TestMethod]
    [DataRow(100.0, 3_600_000.0, 50.0)]
    [DataRow(100.0, 1_800_000.0, 86.60254037844386)]
    [DataRow(100.0, 2_700_000.0, 70.71067811865476)]
    [DataRow(100.0, -2_700_000.0, 70.71067811865476)]
    [DataRow(100.0, 7_200_000.0, -50.0)]
    [DataRow(100.0, 8_100_000.0, -70.71067811865476)]
    [DataRow(2.0, 21_600_001.0, 2.0 - 8.4616e-14)]
    [DataRow(1_099_511_627_776.0, 3_600_000.0, 549_755_813_888.0)]
    public void Cosine_OtherAnglesAreXTimesTheCosine(double x, double angle, double expected)
    {
        AreClose(expected, FormulaOperators.Cosine(x, angle), 1e-14);
    }

    // ---- max, min ----

    [TestMethod]
    [DataRow(1.0, 2.0, 2.0)]
    [DataRow(2.0, 1.0, 2.0)]
    [DataRow(-1.0, -2.0, -1.0)]
    [DataRow(5.0, 5.0, 5.0)]
    [DataRow(0.0, -1.0, 0.0)]
    public void Maximum_ReturnsTheLargerOperand(double x, double y, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.Maximum(x, y));
    }

    [TestMethod]
    [DataRow(1.0, 2.0, 1.0)]
    [DataRow(2.0, 1.0, 1.0)]
    [DataRow(-1.0, -2.0, -2.0)]
    [DataRow(5.0, 5.0, 5.0)]
    [DataRow(0.0, 1.0, 0.0)]
    public void Minimum_ReturnsTheSmallerOperand(double x, double y, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.Minimum(x, y));
    }

    [TestMethod]
    public void MaximumAndMinimum_ZeroOfEitherSignGivesPositiveZero()
    {
        IsPositiveZero(FormulaOperators.Maximum(-0.0, -0.0));
        IsPositiveZero(FormulaOperators.Minimum(0.0, -0.0));
        IsPositiveZero(FormulaOperators.Minimum(-0.0, 0.0));
    }

    // ---- mod ----

    [TestMethod]
    [DataRow(3.0, 4.0, 0.0, 5.0)]
    [DataRow(0.0, 3.0, 4.0, 5.0)]
    [DataRow(1.0, 2.0, 2.0, 3.0)]
    [DataRow(-3.0, -4.0, 0.0, 5.0)]
    [DataRow(0.0, 0.0, 0.0, 0.0)]
    [DataRow(2.0, 3.0, 6.0, 7.0)]
    public void Modulus_IsTheLengthOfTheVector(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.Modulus(x, y, z));
    }

    [TestMethod]
    public void Modulus_AddsTheSquaresFromLeftToRight()
    {
        double x = 1.0e16;
        double y = 1.0;
        double z = 1.0;
        // (x*x + y*y) + z*z in double: the ones are lost against 1e32 one at a time, as the spec's order says.
        Assert.AreEqual(Math.Sqrt((x * x) + (y * y) + (z * z)), FormulaOperators.Modulus(x, y, z));
        Assert.AreEqual(1.0e16, FormulaOperators.Modulus(x, y, z));
    }

    [TestMethod]
    public void Modulus_SquareOfAnOperandOfTheLiteralLimitIsFinite()
    {
        double big = 1_099_511_627_776.0;
        AreClose(big * Math.Sqrt(3.0), FormulaOperators.Modulus(big, big, big), 1e-15);
    }

    // ---- pin ----

    [TestMethod]
    [DataRow(0.0, 5.0, 10.0, 5.0)]
    [DataRow(0.0, -5.0, 10.0, 0.0)]
    [DataRow(0.0, 15.0, 10.0, 10.0)]
    [DataRow(0.0, 0.0, 10.0, 0.0)]
    [DataRow(0.0, 10.0, 10.0, 10.0)]
    [DataRow(-10.0, -5.0, -1.0, -5.0)]
    [DataRow(-10.0, -20.0, -1.0, -10.0)]
    [DataRow(-10.0, 0.0, -1.0, -1.0)]
    [DataRow(4.0, 4.0, 4.0, 4.0)]
    public void Pin_LimitsYToTheRangeXToZ(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.Pin(x, y, z));
    }

    [TestMethod]
    [DataRow(10.0, 5.0, 0.0, 10.0)]
    [DataRow(10.0, 15.0, 0.0, 0.0)]
    [DataRow(10.0, 10.0, 0.0, 0.0)]
    [DataRow(10.0, 0.0, 0.0, 10.0)]
    [DataRow(10.0, 7.0, 3.0, 10.0)]
    [DataRow(10.0, 20.0, 3.0, 3.0)]
    public void Pin_LowerLimitAboveTheUpperOne_IsTheFormulaAsWritten(double x, double y, double z, double expected)
    {
        // y < x gives x; otherwise y > z gives z (always, as y >= x > z); y itself is never the result.
        Assert.AreEqual(expected, FormulaOperators.Pin(x, y, z));
    }

    [TestMethod]
    public void Pin_ZeroOfEitherSignGivesPositiveZero()
    {
        IsPositiveZero(FormulaOperators.Pin(-0.0, -5.0, 10.0));
        IsPositiveZero(FormulaOperators.Pin(0.0, 5.0, -0.0));
    }

    // ---- sat2 ----

    [TestMethod]
    [DataRow(100.0, 3.0, 4.0, 80.0)]
    [DataRow(100.0, 3.0, -4.0, -80.0)]
    [DataRow(-100.0, 3.0, 4.0, -80.0)]
    [DataRow(100.0, 0.0, 5.0, 100.0)]
    [DataRow(100.0, 0.0, -5.0, -100.0)]
    [DataRow(100.0, 5.0, 0.0, 0.0)]
    [DataRow(100.0, -5.0, 0.0, 0.0)]
    public void SinArcTan2_ComputesXTimesTheSineOfTheDirection(double x, double y, double z, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.SinArcTan2(x, y, z));
    }

    [TestMethod]
    public void SinArcTan2_DiagonalIsXTimesSin45()
    {
        AreClose(100.0 * Math.Sin(Math.PI / 4.0), FormulaOperators.SinArcTan2(100.0, 1.0, 1.0));
    }

    [TestMethod]
    public void SinArcTan2_BothDirectionOperandsZeroGivesPositiveZero()
    {
        IsPositiveZero(FormulaOperators.SinArcTan2(100.0, 0.0, 0.0));
        IsPositiveZero(FormulaOperators.SinArcTan2(-100.0, 0.0, 0.0));
        IsPositiveZero(FormulaOperators.SinArcTan2(-100.0, -0.0, -0.0));
    }

    [TestMethod]
    public void SinArcTan2_OnTheNegativeXAxisIsExactlyZero_NotTheSineOfTheDoubleNearestPi()
    {
        IsPositiveZero(FormulaOperators.SinArcTan2(100.0, -1.0, 0.0));
        IsPositiveZero(FormulaOperators.SinArcTan2(100.0, -1.0, -0.0));
    }

    [TestMethod]
    public void SinArcTan2_NeverOverflowsOrUnderflowsInTheDirection()
    {
        AreClose(80.0, FormulaOperators.SinArcTan2(100.0, 3e200, 4e200));
        AreClose(80.0, FormulaOperators.SinArcTan2(100.0, 3e-200, 4e-200));
    }

    // ---- sin ----

    [TestMethod]
    [DataRow(100.0, 0.0, 0.0)]
    [DataRow(100.0, 5_400_000.0, 100.0)]
    [DataRow(100.0, 10_800_000.0, 0.0)]
    [DataRow(100.0, 16_200_000.0, -100.0)]
    [DataRow(100.0, 21_600_000.0, 0.0)]
    [DataRow(100.0, -5_400_000.0, -100.0)]
    [DataRow(100.0, -10_800_000.0, 0.0)]
    [DataRow(100.0, -16_200_000.0, 100.0)]
    [DataRow(100.0, 5_400_000.0 * 1_000_001.0, 100.0)]
    [DataRow(100.0, 5_400_000.0 * 1_000_003.0, -100.0)]
    [DataRow(-100.0, 5_400_000.0, -100.0)]
    public void Sine_QuarterTurnsAreExact(double x, double angle, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.Sine(x, angle));
    }

    [TestMethod]
    public void Sine_ExactZerosAreNeverNegative()
    {
        IsPositiveZero(FormulaOperators.Sine(-100.0, 0.0));
        IsPositiveZero(FormulaOperators.Sine(-100.0, 10_800_000.0));
        IsPositiveZero(FormulaOperators.Sine(100.0, -0.0));
    }

    [TestMethod]
    [DataRow(100.0, 1_800_000.0, 50.0)]
    [DataRow(100.0, 3_600_000.0, 86.60254037844386)]
    [DataRow(100.0, 2_700_000.0, 70.71067811865476)]
    [DataRow(100.0, -2_700_000.0, -70.71067811865476)]
    [DataRow(100.0, 12_600_000.0, -50.0)]
    [DataRow(100.0, 1.0, 100.0 * 2.908882086657216e-7)]
    [DataRow(1_099_511_627_776.0, 1_800_000.0, 549_755_813_888.0)]
    public void Sine_OtherAnglesAreXTimesTheSine(double x, double angle, double expected)
    {
        AreClose(expected, FormulaOperators.Sine(x, angle), 1e-14);
    }

    // ---- sqrt ----

    [TestMethod]
    [DataRow(16.0, 4.0)]
    [DataRow(0.0, 0.0)]
    [DataRow(1.0, 1.0)]
    [DataRow(0.25, 0.5)]
    [DataRow(1_099_511_627_776.0, 1_048_576.0)]
    public void SquareRoot_ComputesTheRoot(double x, double expected)
    {
        Assert.AreEqual(expected, FormulaOperators.SquareRoot(x));
    }

    [TestMethod]
    public void SquareRoot_IsCorrectlyRounded()
    {
        Assert.AreEqual(Math.Sqrt(2.0), FormulaOperators.SquareRoot(2.0));
        Assert.AreEqual(1.4142135623730951, FormulaOperators.SquareRoot(2.0));
    }

    [TestMethod]
    public void SquareRoot_NegativeGivesZero()
    {
        IsPositiveZero(FormulaOperators.SquareRoot(-1.0));
        IsPositiveZero(FormulaOperators.SquareRoot(-1_099_511_627_776.0));
        IsPositiveZero(FormulaOperators.SquareRoot(double.NegativeInfinity));
        IsPositiveZero(FormulaOperators.SquareRoot(-0.0));
    }

    // ---- tan ----

    [TestMethod]
    [DataRow(100.0, 2_700_000.0, 100.0)]
    [DataRow(100.0, 3_600_000.0, 173.20508075688772)]
    [DataRow(100.0, 1_800_000.0, 57.735026918962575)]
    [DataRow(100.0, -2_700_000.0, -100.0)]
    [DataRow(100.0, 8_100_000.0, -100.0)]
    [DataRow(-100.0, 2_700_000.0, -100.0)]
    public void Tangent_OtherAnglesAreXTimesTheTangent(double x, double angle, double expected)
    {
        AreClose(expected, FormulaOperators.Tangent(x, angle), 1e-14);
    }

    [TestMethod]
    [DataRow(100.0, 0.0)]
    [DataRow(100.0, 10_800_000.0)]
    [DataRow(100.0, 21_600_000.0)]
    [DataRow(100.0, -10_800_000.0)]
    public void Tangent_EvenQuarterTurnsAreZero(double x, double angle)
    {
        IsPositiveZero(FormulaOperators.Tangent(x, angle));
    }

    [TestMethod]
    [DataRow(100.0, 5_400_000.0)]
    [DataRow(100.0, 16_200_000.0)]
    [DataRow(100.0, -5_400_000.0)]
    [DataRow(-100.0, -16_200_000.0)]
    [DataRow(0.0, 5_400_000.0)]
    [DataRow(100.0, 5_400_000.0 * 1_000_001.0)]
    public void Tangent_OddQuarterTurnsAreInfiniteAndGiveZero(double x, double angle)
    {
        IsPositiveZero(FormulaOperators.Tangent(x, angle));
    }

    [TestMethod]
    public void Tangent_NextToAPoleIsLargeAndFinite()
    {
        // One unit (1/60,000 degree) past 90 degrees: tan = -1 / (pi / 10,800,000).
        double expected = -100.0 / (Math.PI / 10_800_000.0);
        AreClose(expected, FormulaOperators.Tangent(100.0, 5_400_001.0), 1e-8);
        AreClose(-expected, FormulaOperators.Tangent(100.0, 5_399_999.0), 1e-8);
    }

    [TestMethod]
    public void Tangent_NonFiniteResultsGiveZero()
    {
        IsPositiveZero(FormulaOperators.Tangent(double.PositiveInfinity, 2_700_000.0));
        IsPositiveZero(FormulaOperators.Tangent(double.NaN, 2_700_000.0));
        IsPositiveZero(FormulaOperators.Tangent(100.0, double.PositiveInfinity));
        IsPositiveZero(FormulaOperators.Tangent(100.0, double.NaN));
        IsPositiveZero(FormulaOperators.Tangent(double.MaxValue, 5_399_999.0));
    }

    // ---- val ----

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(42.0)]
    [DataRow(-42.5)]
    [DataRow(1_099_511_627_776.0)]
    public void Value_ReturnsTheOperand(double x)
    {
        Assert.AreEqual(x, FormulaOperators.Value(x));
    }

    [TestMethod]
    public void Value_NegativeZero_IsPositiveZero()
    {
        IsPositiveZero(FormulaOperators.Value(-0.0));
    }

    // ---- the dispatch ----

    [TestMethod]
    public void Evaluate_DispatchesEveryOperatorToItsMethod()
    {
        Assert.AreEqual(FormulaOperators.MultiplyDivide(10.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.MultiplyDivide, 10.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.AddSubtract(10.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.AddSubtract, 10.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.AddDivide(10.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.AddDivide, 10.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.IfElse(1.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.IfElse, 1.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.Absolute(-10.0), FormulaOperators.Evaluate(GuideOperator.Absolute, -10.0));
        Assert.AreEqual(FormulaOperators.ArcTan2(10.0, 3.0), FormulaOperators.Evaluate(GuideOperator.ArcTan2, 10.0, 3.0));
        Assert.AreEqual(FormulaOperators.CosArcTan2(10.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.CosArcTan2, 10.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.Cosine(10.0, 3_000_000.0), FormulaOperators.Evaluate(GuideOperator.Cosine, 10.0, 3_000_000.0));
        Assert.AreEqual(FormulaOperators.Maximum(10.0, 3.0), FormulaOperators.Evaluate(GuideOperator.Maximum, 10.0, 3.0));
        Assert.AreEqual(FormulaOperators.Minimum(10.0, 3.0), FormulaOperators.Evaluate(GuideOperator.Minimum, 10.0, 3.0));
        Assert.AreEqual(FormulaOperators.Modulus(10.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.Modulus, 10.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.Pin(1.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.Pin, 1.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.SinArcTan2(10.0, 3.0, 4.0), FormulaOperators.Evaluate(GuideOperator.SinArcTan2, 10.0, 3.0, 4.0));
        Assert.AreEqual(FormulaOperators.Sine(10.0, 3_000_000.0), FormulaOperators.Evaluate(GuideOperator.Sine, 10.0, 3_000_000.0));
        Assert.AreEqual(FormulaOperators.SquareRoot(10.0), FormulaOperators.Evaluate(GuideOperator.SquareRoot, 10.0));
        Assert.AreEqual(FormulaOperators.Tangent(10.0, 3_000_000.0), FormulaOperators.Evaluate(GuideOperator.Tangent, 10.0, 3_000_000.0));
        Assert.AreEqual(FormulaOperators.Value(10.0), FormulaOperators.Evaluate(GuideOperator.Value, 10.0));
    }

    [TestMethod]
    public void Evaluate_CoversEveryMemberOfTheEnumeration()
    {
        foreach (GuideOperator op in Enum.GetValues<GuideOperator>())
        {
            double value = FormulaOperators.Evaluate(op, 3.0, 4.0, 5.0);
            Assert.IsTrue(double.IsFinite(value), op.ToString());
        }
    }

    [TestMethod]
    public void Evaluate_UnusedOperandsDoNotChangeTheResult()
    {
        Assert.AreEqual(FormulaOperators.Evaluate(GuideOperator.Sine, 10.0, 3_000_000.0), FormulaOperators.Evaluate(GuideOperator.Sine, 10.0, 3_000_000.0, 999.0));
        Assert.AreEqual(FormulaOperators.Evaluate(GuideOperator.Value, 10.0), FormulaOperators.Evaluate(GuideOperator.Value, 10.0, 7.0, 8.0));
        Assert.AreEqual(FormulaOperators.Evaluate(GuideOperator.Absolute, -10.0), FormulaOperators.Evaluate(GuideOperator.Absolute, -10.0, double.NaN, double.NaN));
    }

    [TestMethod]
    public void Evaluate_AnOperatorOutsideTheEnumerationThrowsArgumentOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FormulaOperators.Evaluate((GuideOperator)99, 1.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FormulaOperators.Evaluate((GuideOperator)(-1), 1.0));
    }

    [TestMethod]
    public void Evaluate_ParsedFormulaText_GivesTheValuesOfTheFormula()
    {
        // The parse and the evaluation agree on the operand order: roundRect-style guides with w = 1000, h = 500, adj = 16667.
        const double Width = 1000.0;
        const double Height = 500.0;
        double ss = FormulaOperators.Evaluate(GuideOperator.Minimum, Width, Height);
        double maxAdj = FormulaOperators.Evaluate(GuideOperator.MultiplyDivide, 50000.0, Width, ss);
        double a = FormulaOperators.Evaluate(GuideOperator.Pin, 0.0, 16667.0, maxAdj);
        double x1 = FormulaOperators.Evaluate(GuideOperator.MultiplyDivide, ss, a, 100000.0);
        Assert.AreEqual(500.0, ss);
        Assert.AreEqual(100000.0, maxAdj);
        Assert.AreEqual(16667.0, a);
        Assert.AreEqual(83.335, x1, 1e-9);
    }

    // ---- no negative zero, no exception ----

    [TestMethod]
    public void Evaluate_NeverReturnsNegativeZeroAndNeverThrows_ForAnyOperandsOfTheGrid()
    {
        foreach (GuideOperator op in Enum.GetValues<GuideOperator>())
        {
            foreach (double x in s_operandSamples)
            {
                foreach (double y in s_operandSamples)
                {
                    foreach (double z in s_operandSamples)
                    {
                        double value = FormulaOperators.Evaluate(op, x, y, z);
                        if (BitConverter.DoubleToInt64Bits(value) == long.MinValue)
                        {
                            Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"{GuideFormula.TokenOf(op)} {x:R} {y:R} {z:R} gave -0."));
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Evaluate_NonFiniteOperands_DoNotThrow()
    {
        double[] nonFinite = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        foreach (GuideOperator op in Enum.GetValues<GuideOperator>())
        {
            foreach (double x in nonFinite)
            {
                _ = FormulaOperators.Evaluate(op, x, 1.0, 1.0);
                _ = FormulaOperators.Evaluate(op, 1.0, x, 1.0);
                _ = FormulaOperators.Evaluate(op, 1.0, 1.0, x);
                _ = FormulaOperators.Evaluate(op, x, x, x);
            }
        }

        Assert.IsTrue(double.IsNaN(FormulaOperators.Evaluate(GuideOperator.Sine, 1.0, double.PositiveInfinity)));
        Assert.IsTrue(double.IsNaN(FormulaOperators.Evaluate(GuideOperator.Cosine, 1.0, double.NaN)));
    }

    // ---- the trigonometry agrees with the platform ----

    [TestMethod]
    public void TrigonometricOperators_AgreeWithThePlatformFunctionsOverAGridOfAngles()
    {
        int checkedAngles = 0;
        for (double angle = -3 * 21_600_000.0 + 12_345.0; angle <= 3 * 21_600_000.0; angle += 123_457.0)
        {
            double radians = angle * Math.PI / 10_800_000.0;
            AreClose(250.0 * Math.Cos(radians), FormulaOperators.Cosine(250.0, angle), 1e-11);
            AreClose(250.0 * Math.Sin(radians), FormulaOperators.Sine(250.0, angle), 1e-11);
            double tan = 250.0 * Math.Tan(radians);
            AreClose(tan, FormulaOperators.Tangent(250.0, angle), 1e-9);
            checkedAngles++;
        }

        Assert.IsGreaterThan(900, checkedAngles);
    }

    [TestMethod]
    public void ArcTan2_AgreesWithThePlatformFunctionOverAGridOfPoints()
    {
        int points = 0;
        for (double x = -9.0; x <= 9.0; x += 1.5)
        {
            for (double y = -9.0; y <= 9.0; y += 1.5)
            {
                if (x == 0.0 || y == 0.0)
                {
                    continue;
                }

                AreClose(Math.Atan2(y, x) * 10_800_000.0 / Math.PI, FormulaOperators.ArcTan2(x, y), 1e-13);
                points++;
            }
        }

        Assert.IsGreaterThan(100, points);
    }

    [TestMethod]
    public void CosAndSinArcTan2_AgreeWithTheTrigonometricFormOverAGridOfDirections()
    {
        for (double y = -8.0; y <= 8.0; y += 1.0)
        {
            for (double z = -8.0; z <= 8.0; z += 1.0)
            {
                if (y == 0.0 && z == 0.0)
                {
                    continue;
                }

                double angle = Math.Atan2(z, y);
                AreClose(1234.0 * Math.Cos(angle), FormulaOperators.CosArcTan2(1234.0, y, z), 1e-12);
                AreClose(1234.0 * Math.Sin(angle), FormulaOperators.SinArcTan2(1234.0, y, z), 1e-12);
            }
        }
    }

    [TestMethod]
    public void AngleRoundTrip_ArcTan2OfCosAndSinOfAnAngleGivesTheAngle()
    {
        for (double angle = -10_000_000.0; angle <= 10_000_000.0; angle += 333_333.0)
        {
            double x = FormulaOperators.Cosine(1000.0, angle);
            double y = FormulaOperators.Sine(1000.0, angle);
            AreClose(angle, FormulaOperators.ArcTan2(x, y), 1e-9);
        }
    }
}
