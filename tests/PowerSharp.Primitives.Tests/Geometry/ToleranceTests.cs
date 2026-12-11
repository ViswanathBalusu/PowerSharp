// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-096")]
public sealed class ToleranceTests
{
    private const float Epsilon = Tolerance.PagePoints;

    [TestMethod]
    public void PagePoints_Value_IsOneFourThousandNinetySixthOfAPoint()
    {
        double actual = Tolerance.PagePoints;

        Assert.AreEqual(Math.ScaleB(1d, -12), actual);
        Assert.AreEqual(1d, actual * 4096d);
    }

    [TestMethod]
    public void NearlyEqual_FloatsAtAndBeyondTheDefaultEpsilon_AcceptsOnlyTheClosePair()
    {
        float atLimit = 1f + Epsilon;
        float beyond = MathF.BitIncrement(atLimit);

        Assert.IsTrue(Tolerance.NearlyEqual(1f, 1f));
        Assert.IsTrue(Tolerance.NearlyEqual(1f, atLimit));
        Assert.IsTrue(Tolerance.NearlyEqual(atLimit, 1f));
        Assert.IsFalse(Tolerance.NearlyEqual(1f, beyond));
        Assert.IsTrue(Tolerance.NearlyEqual(1f, 1.0001f));
        Assert.IsFalse(Tolerance.NearlyEqual(1f, 1.001f));
    }

    [TestMethod]
    public void NearlyEqual_ExplicitEpsilon_ReplacesTheDefault()
    {
        Assert.IsTrue(Tolerance.NearlyEqual(100f, 100.5f, 0.5f));
        Assert.IsFalse(Tolerance.NearlyEqual(100f, 100.5f, 0.25f));
        Assert.IsTrue(Tolerance.NearlyEqual(1f, 1f, 0f));
        Assert.IsFalse(Tolerance.NearlyEqual(1f, MathF.BitIncrement(1f), 0f));
    }

    [TestMethod]
    public void NearlyEqual_PositiveAndNegativeZero_AreEqualEvenWithZeroEpsilon()
    {
        Assert.IsTrue(Tolerance.NearlyEqual(0f, -0f, 0f));
        Assert.IsTrue(Tolerance.NearlyEqual(0d, -0d, 0d));
    }

    [TestMethod]
    public void NearlyEqual_NaN_IsNeverEqualNotEvenToItself()
    {
        Assert.IsFalse(Tolerance.NearlyEqual(float.NaN, float.NaN));
        Assert.IsFalse(Tolerance.NearlyEqual(float.NaN, 0f));
        Assert.IsFalse(Tolerance.NearlyEqual(0f, float.NaN, float.PositiveInfinity));
        Assert.IsFalse(Tolerance.NearlyEqual(double.NaN, double.NaN, 1d));
    }

    [TestMethod]
    public void NearlyEqual_Infinities_AreEqualOnlyToTheSameInfinity()
    {
        Assert.IsTrue(Tolerance.NearlyEqual(float.PositiveInfinity, float.PositiveInfinity));
        Assert.IsTrue(Tolerance.NearlyEqual(float.NegativeInfinity, float.NegativeInfinity));
        Assert.IsFalse(Tolerance.NearlyEqual(float.PositiveInfinity, float.NegativeInfinity));
        Assert.IsFalse(Tolerance.NearlyEqual(float.PositiveInfinity, float.MaxValue));
        Assert.IsFalse(Tolerance.NearlyEqual(float.MaxValue, float.PositiveInfinity, 1e30f));
        Assert.IsTrue(Tolerance.NearlyEqual(double.NegativeInfinity, double.NegativeInfinity, 0d));
    }

    [TestMethod]
    public void NearlyEqual_OppositeExtremes_DoesNotOverflowIntoEquality()
    {
        Assert.IsFalse(Tolerance.NearlyEqual(float.MaxValue, float.MinValue));
        Assert.IsFalse(Tolerance.NearlyEqual(double.MaxValue, double.MinValue, 1d));
    }

    [TestMethod]
    public void NearlyEqual_Doubles_UseTheGivenEpsilon()
    {
        Assert.IsTrue(Tolerance.NearlyEqual(1d, 1d + 1e-9, 1e-8));
        Assert.IsFalse(Tolerance.NearlyEqual(1d, 1d + 1e-7, 1e-8));
        Assert.IsTrue(Tolerance.NearlyEqual(1d, 1d + (1d / 4096d), Tolerance.PagePoints));
    }

    [TestMethod]
    [DataRow(-1f)]
    [DataRow(float.NaN)]
    [DataRow(float.NegativeInfinity)]
    public void NearlyEqual_InvalidEpsilon_Throws(float epsilon)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Tolerance.NearlyEqual(1f, 1f, epsilon));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tolerance.NearlyEqual(1d, 1d, epsilon));
    }

    [TestMethod]
    public void NearlyEqual_InfiniteEpsilon_AcceptsEveryFinitePair()
    {
        Assert.IsTrue(Tolerance.NearlyEqual(float.MaxValue, float.MinValue, float.PositiveInfinity));
    }

    [TestMethod]
    public void NearlyEqual_PageTypes_CompareEveryComponent()
    {
        PointF point = new(1f, 2f);
        SizeF size = new(3f, 4f);
        RectangleF rect = new(1f, 2f, 3f, 4f);
        float close = Epsilon / 2f;
        float far = Epsilon * 2f;

        Assert.IsTrue(Tolerance.NearlyEqual(point, new PointF(1f + close, 2f - close)));
        Assert.IsFalse(Tolerance.NearlyEqual(point, new PointF(1f, 2f + far)));
        Assert.IsTrue(Tolerance.NearlyEqual(size, new SizeF(3f + close, 4f)));
        Assert.IsFalse(Tolerance.NearlyEqual(size, new SizeF(3f, 4f + far)));
        Assert.IsTrue(Tolerance.NearlyEqual(rect, new RectangleF(1f, 2f, 3f, 4f + close)));
        Assert.IsFalse(Tolerance.NearlyEqual(rect, new RectangleF(1f, 2f, 3f + far, 4f)));
        Assert.IsFalse(Tolerance.NearlyEqual(rect, new RectangleF(1f + far, 2f, 3f, 4f)));
        Assert.IsTrue(Tolerance.NearlyEqual(point, new PointF(1.5f, 2f), 0.5f));
        Assert.IsTrue(Tolerance.NearlyEqual(size, new SizeF(3.5f, 4f), 0.5f));
        Assert.IsTrue(Tolerance.NearlyEqual(rect, new RectangleF(1f, 2.5f, 3f, 4f), 0.5f));
        Assert.IsFalse(Tolerance.NearlyEqual(new PointF(float.NaN, 0f), new PointF(float.NaN, 0f)));
    }

    [TestMethod]
    public void UlpDistance_Doubles_CountsRepresentableValuesBetween()
    {
        double one = 1d;
        double next = double.BitIncrement(one);
        double afterNext = double.BitIncrement(next);

        Assert.AreEqual(0UL, Tolerance.UlpDistance(one, one));
        Assert.AreEqual(1UL, Tolerance.UlpDistance(one, next));
        Assert.AreEqual(1UL, Tolerance.UlpDistance(next, one));
        Assert.AreEqual(2UL, Tolerance.UlpDistance(one, afterNext));
        Assert.AreEqual(1UL, Tolerance.UlpDistance(double.BitDecrement(one), one));
    }

    [TestMethod]
    public void UlpDistance_DoublesAcrossZero_CountsThroughTheZero()
    {
        Assert.AreEqual(0UL, Tolerance.UlpDistance(0d, -0d));
        Assert.AreEqual(1UL, Tolerance.UlpDistance(0d, double.Epsilon));
        Assert.AreEqual(1UL, Tolerance.UlpDistance(-0d, double.Epsilon));
        Assert.AreEqual(1UL, Tolerance.UlpDistance(0d, -double.Epsilon));
        Assert.AreEqual(2UL, Tolerance.UlpDistance(-double.Epsilon, double.Epsilon));
        Assert.AreEqual(2UL, Tolerance.UlpDistance(double.Epsilon, -double.Epsilon));
        Assert.AreEqual(5UL, Tolerance.UlpDistance(-2 * double.Epsilon, 3 * double.Epsilon));
    }

    [TestMethod]
    public void UlpDistance_DoubleSubnormals_AreOneApartAndContinueIntoTheNormalRange()
    {
        double largestSubnormal = BitConverter.Int64BitsToDouble(0x000FFFFFFFFFFFFFL);
        double smallestNormal = BitConverter.Int64BitsToDouble(0x0010000000000000L);

        Assert.AreEqual(1UL, Tolerance.UlpDistance(largestSubnormal, smallestNormal));
        Assert.AreEqual(double.Epsilon, BitConverter.Int64BitsToDouble(1L));
        Assert.AreEqual(0x000FFFFFFFFFFFFFUL, Tolerance.UlpDistance(0d, largestSubnormal));
        Assert.AreEqual(0x0010000000000000UL, Tolerance.UlpDistance(0d, smallestNormal));
        Assert.AreEqual(0x0020000000000000UL, Tolerance.UlpDistance(-smallestNormal, smallestNormal));
    }

    [TestMethod]
    public void UlpDistance_DoubleExtremes_DoNotOverflow()
    {
        Assert.AreEqual(1UL, Tolerance.UlpDistance(double.MaxValue, double.PositiveInfinity));
        Assert.AreEqual(1UL, Tolerance.UlpDistance(double.MinValue, double.NegativeInfinity));
        Assert.AreEqual(0xFFE0000000000000UL, Tolerance.UlpDistance(double.NegativeInfinity, double.PositiveInfinity));
        Assert.AreEqual(0xFFDFFFFFFFFFFFFEUL, Tolerance.UlpDistance(double.MinValue, double.MaxValue));
    }

    [TestMethod]
    public void UlpDistance_DoubleNaN_IsMaximal()
    {
        Assert.AreEqual(ulong.MaxValue, Tolerance.UlpDistance(double.NaN, 1d));
        Assert.AreEqual(ulong.MaxValue, Tolerance.UlpDistance(1d, double.NaN));
        Assert.AreEqual(ulong.MaxValue, Tolerance.UlpDistance(double.NaN, double.NaN));
    }

    [TestMethod]
    public void UlpDistance_Floats_CountsRepresentableValuesBetween()
    {
        Assert.AreEqual(0U, Tolerance.UlpDistance(1f, 1f));
        Assert.AreEqual(1U, Tolerance.UlpDistance(1f, MathF.BitIncrement(1f)));
        Assert.AreEqual(1U, Tolerance.UlpDistance(MathF.BitDecrement(1f), 1f));
        Assert.AreEqual(3U, Tolerance.UlpDistance(1f, MathF.BitIncrement(MathF.BitIncrement(MathF.BitIncrement(1f)))));
    }

    [TestMethod]
    public void UlpDistance_FloatsAcrossZeroAndSubnormals_CountsThroughTheZero()
    {
        float largestSubnormal = BitConverter.Int32BitsToSingle(0x007FFFFF);
        float smallestNormal = BitConverter.Int32BitsToSingle(0x00800000);

        Assert.AreEqual(0U, Tolerance.UlpDistance(0f, -0f));
        Assert.AreEqual(1U, Tolerance.UlpDistance(0f, float.Epsilon));
        Assert.AreEqual(2U, Tolerance.UlpDistance(-float.Epsilon, float.Epsilon));
        Assert.AreEqual(1U, Tolerance.UlpDistance(largestSubnormal, smallestNormal));
        Assert.AreEqual(0x007FFFFFU, Tolerance.UlpDistance(0f, largestSubnormal));
        Assert.AreEqual(0x01000000U, Tolerance.UlpDistance(-smallestNormal, smallestNormal));
    }

    [TestMethod]
    public void UlpDistance_FloatExtremesAndNaN_DoNotOverflow()
    {
        Assert.AreEqual(1U, Tolerance.UlpDistance(float.MaxValue, float.PositiveInfinity));
        Assert.AreEqual(0xFF000000U, Tolerance.UlpDistance(float.NegativeInfinity, float.PositiveInfinity));
        Assert.AreEqual(uint.MaxValue, Tolerance.UlpDistance(float.NaN, 1f));
        Assert.AreEqual(uint.MaxValue, Tolerance.UlpDistance(1f, float.NaN));
    }

    [TestMethod]
    public void WithinUlps_Doubles_AcceptsUpToTheLimit()
    {
        double two = double.BitIncrement(double.BitIncrement(1d));

        Assert.IsTrue(Tolerance.WithinUlps(1d, 1d, 0));
        Assert.IsFalse(Tolerance.WithinUlps(1d, double.BitIncrement(1d), 0));
        Assert.IsTrue(Tolerance.WithinUlps(1d, two, 2));
        Assert.IsTrue(Tolerance.WithinUlps(two, 1d, 2));
        Assert.IsFalse(Tolerance.WithinUlps(1d, two, 1));
    }

    [TestMethod]
    public void WithinUlps_DoublesAcrossZero_UsesTheDistanceThroughZero()
    {
        Assert.IsTrue(Tolerance.WithinUlps(0d, -0d, 0));
        Assert.IsTrue(Tolerance.WithinUlps(-double.Epsilon, double.Epsilon, 2));
        Assert.IsFalse(Tolerance.WithinUlps(-double.Epsilon, double.Epsilon, 1));
        Assert.IsTrue(Tolerance.WithinUlps(double.Epsilon, -0d, 1));
    }

    [TestMethod]
    public void WithinUlps_Doubles_HandlesNaNInfinitiesAndTheLargestLimit()
    {
        Assert.IsFalse(Tolerance.WithinUlps(double.NaN, double.NaN, int.MaxValue));
        Assert.IsFalse(Tolerance.WithinUlps(1d, double.NaN, int.MaxValue));
        Assert.IsTrue(Tolerance.WithinUlps(double.PositiveInfinity, double.PositiveInfinity, 0));
        Assert.IsFalse(Tolerance.WithinUlps(double.PositiveInfinity, double.NegativeInfinity, int.MaxValue));
        Assert.IsTrue(Tolerance.WithinUlps(double.MaxValue, double.PositiveInfinity, 1));
    }

    [TestMethod]
    public void WithinUlps_Floats_AcceptsUpToTheLimit()
    {
        float two = MathF.BitIncrement(MathF.BitIncrement(1f));

        Assert.IsTrue(Tolerance.WithinUlps(1f, 1f, 0));
        Assert.IsFalse(Tolerance.WithinUlps(1f, two, 1));
        Assert.IsTrue(Tolerance.WithinUlps(1f, two, 2));
        Assert.IsTrue(Tolerance.WithinUlps(-float.Epsilon, float.Epsilon, 2));
        Assert.IsFalse(Tolerance.WithinUlps(-float.Epsilon, float.Epsilon, 1));
        Assert.IsFalse(Tolerance.WithinUlps(float.NaN, 1f, int.MaxValue));
        Assert.IsFalse(Tolerance.WithinUlps(float.NegativeInfinity, float.PositiveInfinity, int.MaxValue));
    }

    [TestMethod]
    public void WithinUlps_NegativeLimit_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Tolerance.WithinUlps(1d, 1d, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tolerance.WithinUlps(1f, 1f, -1));
    }

    [TestMethod]
    public void WithinUlps_ArithmeticRoundingError_IsAFewUlps()
    {
        double sum = 0.1 + 0.2;

        Assert.IsFalse(Tolerance.WithinUlps(sum, 0.3, 0));
        Assert.IsTrue(Tolerance.WithinUlps(sum, 0.3, 1));
    }
}
