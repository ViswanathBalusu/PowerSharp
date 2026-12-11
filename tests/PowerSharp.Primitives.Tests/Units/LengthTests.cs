// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LengthTests
{
    private const long MinCoordinate = -27_273_042_329_600;
    private const long MaxCoordinate = 27_273_042_316_900;

    [TestMethod]
    [Requirement("FR-CORE-001")]
    public void Default_NoArguments_IsZeroEmu()
    {
        Length value = default;

        Assert.AreEqual(0L, value.Emu);
        Assert.AreEqual(Length.Zero, value);
    }

    [TestMethod]
    [Requirement("FR-CORE-001")]
    [DataRow(0L)]
    [DataRow(914_400L)]
    [DataRow(-1L)]
    [DataRow(long.MaxValue)]
    [DataRow(long.MinValue)]
    public void Constructor_AnyEmuCount_KeepsTheValueExactly(long emu)
    {
        Length value = new(emu);

        Assert.AreEqual(emu, value.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-002")]
    [DataRow(914_400L, Length.EmuPerInch, DisplayName = "inch")]
    [DataRow(360_000L, Length.EmuPerCentimeter, DisplayName = "centimeter")]
    [DataRow(36_000L, Length.EmuPerMillimeter, DisplayName = "millimeter")]
    [DataRow(12_700L, Length.EmuPerPoint, DisplayName = "point")]
    [DataRow(152_400L, Length.EmuPerPica, DisplayName = "pica")]
    [DataRow(635L, Length.EmuPerTwip, DisplayName = "twip")]
    [DataRow(127L, Length.EmuPerCentipoint, DisplayName = "centipoint")]
    [DataRow(360L, Length.EmuPerHundredthMillimeter, DisplayName = "hundredth of a millimeter")]
    [DataRow(9_525L, Length.EmuPerPixelAt96Dpi, DisplayName = "pixel at 96 DPI")]
    public void Constants_EmuPerUnit_HaveTheExactSpecValue(long expected, long actual)
    {
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    [Requirement("FR-CORE-002")]
    public void Constants_MasterUnit_Is1587Point5Emu()
    {
        double perMasterUnit = Length.EmuPerMasterUnit;

        Assert.AreEqual(1_587.5, perMasterUnit);
        Assert.AreEqual(Length.EmuPerInch, 576 * perMasterUnit);
    }

    [TestMethod]
    [Requirement("FR-CORE-002")]
    [DataRow(72L, Length.EmuPerPoint, Length.EmuPerInch, DisplayName = "72 points per inch")]
    [DataRow(12L, Length.EmuPerPoint, Length.EmuPerPica, DisplayName = "12 points per pica")]
    [DataRow(20L, Length.EmuPerTwip, Length.EmuPerPoint, DisplayName = "20 twips per point")]
    [DataRow(100L, Length.EmuPerCentipoint, Length.EmuPerPoint, DisplayName = "100 centipoints per point")]
    [DataRow(10L, Length.EmuPerMillimeter, Length.EmuPerCentimeter, DisplayName = "10 millimeters per centimeter")]
    [DataRow(100L, Length.EmuPerHundredthMillimeter, Length.EmuPerMillimeter, DisplayName = "100 hundredths per millimeter")]
    [DataRow(96L, Length.EmuPerPixelAt96Dpi, Length.EmuPerInch, DisplayName = "96 pixels per inch")]
    public void Constants_Relations_AreMutuallyConsistent(long count, long unit, long whole)
    {
        Assert.AreEqual(whole, count * unit);
    }
    [TestMethod]
    [Requirement("FR-CORE-003")]
    [Requirement("FR-CORE-005")]
    public void Add_TwoLengths_ReturnsTheSum()
    {
        Length result = new Length(Length.EmuPerInch) + new Length(Length.EmuPerPoint);

        Assert.AreEqual(927_100L, result.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Add_ResultExactlyAtLimits_DoesNotThrow()
    {
        Assert.AreEqual(long.MaxValue, (new Length(long.MaxValue - 5) + new Length(5)).Emu);
        Assert.AreEqual(long.MinValue, (new Length(long.MinValue + 5) + new Length(-5)).Emu);
        Assert.AreEqual(-1L, (new Length(long.MaxValue) + new Length(long.MinValue)).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Add_PastLongMaxValue_ThrowsOverflowException()
    {
        Length max = new(long.MaxValue);

        Assert.Throws<OverflowException>(() => max + new Length(1));
        Assert.Throws<OverflowException>(() => new Length(1) + max);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Add_PastLongMinValue_ThrowsOverflowException()
    {
        Length min = new(long.MinValue);

        Assert.Throws<OverflowException>(() => min + new Length(-1));
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Add_InUncheckedContext_StillThrowsOverflowException()
    {
        Length max = new(long.MaxValue);

        Assert.Throws<OverflowException>(() => unchecked(max + new Length(1)));
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Subtract_TwoLengths_ReturnsTheDifference()
    {
        Length result = new Length(10) - new Length(25);

        Assert.AreEqual(-15L, result.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Subtract_PastTheLimits_ThrowsOverflowException()
    {
        Assert.Throws<OverflowException>(() => new Length(long.MinValue) - new Length(1));
        Assert.Throws<OverflowException>(() => new Length(long.MaxValue) - new Length(-1));
        Assert.Throws<OverflowException>(() => new Length(0) - new Length(long.MinValue));
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Subtract_ResultExactlyAtLimits_DoesNotThrow()
    {
        Assert.AreEqual(long.MaxValue, (new Length(long.MaxValue) - Length.Zero).Emu);
        Assert.AreEqual(long.MinValue, (new Length(long.MinValue) - Length.Zero).Emu);
        Assert.AreEqual(long.MaxValue, (new Length(-1) - new Length(long.MinValue)).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Negate_Length_FlipsTheSign()
    {
        Assert.AreEqual(-12_700L, (-new Length(12_700)).Emu);
        Assert.AreEqual(12_700L, (-new Length(-12_700)).Emu);
        Assert.AreEqual(0L, (-Length.Zero).Emu);
        Assert.AreEqual(long.MinValue + 1, (-new Length(long.MaxValue)).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Negate_LongMinValue_ThrowsOverflowException()
    {
        Length min = new(long.MinValue);

        Assert.Throws<OverflowException>(() => -min);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Multiply_ByInteger_ReturnsTheProduct()
    {
        Assert.AreEqual(1_270_000L, (new Length(12_700) * 100L).Emu);
        Assert.AreEqual(-25_400L, (new Length(12_700) * -2L).Emu);
        Assert.AreEqual(0L, (new Length(12_700) * 0L).Emu);
        Assert.AreEqual(12_700L, (new Length(12_700) * 1).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Multiply_PastTheLimits_ThrowsOverflowException()
    {
        Assert.Throws<OverflowException>(() => new Length(long.MaxValue) * 2L);
        Assert.Throws<OverflowException>(() => new Length(long.MinValue) * -1L);
        Assert.Throws<OverflowException>(() => new Length(3_037_000_500) * 3_037_000_500L);
        Assert.Throws<OverflowException>(() => new Length(2) * long.MinValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Multiply_ResultExactlyAtLimits_DoesNotThrow()
    {
        Assert.AreEqual(long.MaxValue, (new Length(long.MaxValue) * 1L).Emu);
        Assert.AreEqual(long.MinValue, (new Length(long.MinValue) * 1L).Emu);
        Assert.AreEqual(long.MinValue, (new Length(long.MinValue / 2) * 2L).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    public void Arithmetic_RandomPairs_MatchesA128BitReferenceOrOverflows()
    {
        Random random = TestRandom.Create();

        for (int i = 0; i < 2_000; i++)
        {
            long a = NextEmu(random);
            long b = NextEmu(random);
            Int128 sum = (Int128)a + b;
            Int128 difference = (Int128)a - b;
            Int128 product = (Int128)a * b;

            AssertArithmetic(sum, () => (new Length(a) + new Length(b)).Emu, a, b);
            AssertArithmetic(difference, () => (new Length(a) - new Length(b)).Emu, a, b);
            AssertArithmetic(product, () => (new Length(a) * b).Emu, a, b);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Abs_NegativeAndPositive_ReturnsTheMagnitude()
    {
        Assert.AreEqual(5L, new Length(-5).Abs().Emu);
        Assert.AreEqual(5L, new Length(5).Abs().Emu);
        Assert.AreEqual(0L, Length.Zero.Abs().Emu);
        Assert.AreEqual(long.MaxValue, new Length(-long.MaxValue).Abs().Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    [Requirement("FR-CORE-005")]
    public void Abs_LongMinValue_ThrowsOverflowException()
    {
        Length min = new(long.MinValue);

        Assert.Throws<OverflowException>(() => min.Abs());
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Min_TwoLengths_ReturnsTheSmaller()
    {
        Length small = new(-3);
        Length large = new(7);

        Assert.AreEqual(small, Length.Min(small, large));
        Assert.AreEqual(small, Length.Min(large, small));
        Assert.AreEqual(small, Length.Min(small, small));
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Max_TwoLengths_ReturnsTheLarger()
    {
        Length small = new(-3);
        Length large = new(7);

        Assert.AreEqual(large, Length.Max(small, large));
        Assert.AreEqual(large, Length.Max(large, small));
        Assert.AreEqual(large, Length.Max(large, large));
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    [DataRow(-50L, -10L, 10L, -10L)]
    [DataRow(50L, -10L, 10L, 10L)]
    [DataRow(5L, -10L, 10L, 5L)]
    [DataRow(-10L, -10L, 10L, -10L)]
    [DataRow(10L, -10L, 10L, 10L)]
    [DataRow(3L, 4L, 4L, 4L)]
    [DataRow(long.MinValue, -1L, 1L, -1L)]
    [DataRow(long.MaxValue, -1L, 1L, 1L)]
    public void Clamp_ValueAndRange_ReturnsTheValueLimitedToTheRange(long value, long min, long max, long expected)
    {
        Length result = new Length(value).Clamp(new Length(min), new Length(max));

        Assert.AreEqual(expected, result.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Clamp_MinGreaterThanMax_ThrowsArgumentExceptionNamingBothBounds()
    {
        Length value = new(5);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => value.Clamp(new Length(1000), new Length(-1000)));

        Assert.Contains("1000", exception.Message);
        Assert.Contains("-1000", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Comparison_Operators_OrderByEmuValue()
    {
        Length low = new(-1);
        Length high = new(1);
        Length alsoHigh = new(1);

        Assert.IsTrue(low < high);
        Assert.IsTrue(low <= high);
        Assert.IsTrue(high > low);
        Assert.IsTrue(high >= low);
        Assert.IsTrue(high <= alsoHigh);
        Assert.IsTrue(high >= alsoHigh);
        Assert.IsFalse(high < alsoHigh);
        Assert.IsFalse(high > alsoHigh);
        Assert.IsFalse(low > high);
        Assert.IsFalse(low >= high);
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Comparison_ExtremeValues_DoNotOverflow()
    {
        Length min = new(long.MinValue);
        Length max = new(long.MaxValue);

        Assert.IsTrue(min < max);
        Assert.IsTrue(max > min);
        Assert.AreEqual(-1, min.CompareTo(max));
        Assert.AreEqual(1, max.CompareTo(min));
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void CompareTo_SortedList_OrdersAscendingByEmu()
    {
        List<Length> values = [new(30), new(-5), new(0), new(long.MaxValue), new(long.MinValue), new(12)];

        values.Sort();

        CollectionAssert.AreEqual(
            new long[] { long.MinValue, -5, 0, 12, 30, long.MaxValue },
            values.Select(static v => v.Emu).ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Equality_SameEmu_IsEqualWithTheSameHash()
    {
        Length first = new(914_400);
        var second = new Length(Length.EmuPerInch);

        Assert.AreEqual(first, second);
        Assert.IsTrue(first == second);
        Assert.IsFalse(first != second);
        Assert.IsTrue(first.Equals(second));
        Assert.IsTrue(first.Equals((object)second));
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreEqual(0, first.CompareTo(second));
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void Equality_DifferentEmu_IsNotEqual()
    {
        Length first = new(1);
        Length second = new(2);

        Assert.AreNotEqual(first, second);
        Assert.IsTrue(first != second);
        Assert.IsFalse(first == second);
        Assert.IsFalse(first.Equals((object?)null));
        Assert.IsFalse(first.Equals((object)1L));
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void GetHashCode_UsedAsDictionaryKey_FindsEqualLengths()
    {
        Dictionary<Length, string> map = new() { [new Length(12_700)] = "one point" };

        Assert.IsTrue(map.TryGetValue(new Length(Length.EmuPerPoint), out string? name));
        Assert.AreEqual("one point", name);
        Assert.IsFalse(map.ContainsKey(new Length(12_701)));
    }

    [TestMethod]
    [Requirement("FR-CORE-005")]
    public void GetHashCode_RandomEqualValues_AreEqual()
    {
        Random random = TestRandom.Create();

        for (int i = 0; i < 500; i++)
        {
            long emu = NextEmu(random);

            Assert.AreEqual(new Length(emu).GetHashCode(), new Length(emu).GetHashCode());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-006")]
    public void Coordinate_Bounds_HaveTheSpecValues()
    {
        Assert.AreEqual(MinCoordinate, Length.MinCoordinate.Emu);
        Assert.AreEqual(MaxCoordinate, Length.MaxCoordinate.Emu);
        Assert.AreEqual(-27_273_042_329_600L, Length.MinCoordinate.Emu);
        Assert.AreEqual(27_273_042_316_900L, Length.MaxCoordinate.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-006")]
    public void IsCoordinate_AroundTheBounds_IsTrueOnlyInsideInclusive()
    {
        Assert.IsTrue(Length.MinCoordinate.IsCoordinate);
        Assert.IsTrue(Length.MaxCoordinate.IsCoordinate);
        Assert.IsTrue(new Length(MinCoordinate + 1).IsCoordinate);
        Assert.IsTrue(new Length(MaxCoordinate - 1).IsCoordinate);
        Assert.IsFalse(new Length(MinCoordinate - 1).IsCoordinate);
        Assert.IsFalse(new Length(MaxCoordinate + 1).IsCoordinate);
        Assert.IsTrue(Length.Zero.IsCoordinate);
        Assert.IsFalse(new Length(long.MinValue).IsCoordinate);
        Assert.IsFalse(new Length(long.MaxValue).IsCoordinate);
    }

    [TestMethod]
    [Requirement("FR-CORE-006")]
    public void IsCoordinate32_AroundTheInt32Bounds_IsTrueOnlyInsideInclusive()
    {
        Assert.IsTrue(new Length(int.MinValue).IsCoordinate32);
        Assert.IsTrue(new Length(int.MaxValue).IsCoordinate32);
        Assert.IsTrue(new Length(int.MinValue + 1L).IsCoordinate32);
        Assert.IsTrue(new Length(int.MaxValue - 1L).IsCoordinate32);
        Assert.IsFalse(new Length(int.MinValue - 1L).IsCoordinate32);
        Assert.IsFalse(new Length(int.MaxValue + 1L).IsCoordinate32);
        Assert.IsTrue(Length.Zero.IsCoordinate32);
        Assert.IsFalse(new Length(long.MinValue).IsCoordinate32);
        Assert.IsFalse(new Length(long.MaxValue).IsCoordinate32);
    }

    [TestMethod]
    [Requirement("FR-CORE-006")]
    public void Coordinate32_IsNarrowerThanCoordinate_ForLengthsBetweenTheRanges()
    {
        Length large = new(int.MaxValue + 1L);

        Assert.IsTrue(large.IsCoordinate);
        Assert.IsFalse(large.IsCoordinate32);
    }

    [TestMethod]
    [Requirement("FR-CORE-009")]
    public void Length_ImplementsTheGenericMathOperatorInterfaces()
    {
        Type length = typeof(Length);

        Assert.IsTrue(length.IsValueType);
        Assert.IsTrue(typeof(IAdditionOperators<Length, Length, Length>).IsAssignableFrom(length));
        Assert.IsTrue(typeof(ISubtractionOperators<Length, Length, Length>).IsAssignableFrom(length));
        Assert.IsTrue(typeof(IMultiplyOperators<Length, long, Length>).IsAssignableFrom(length));
        Assert.IsTrue(typeof(IUnaryNegationOperators<Length, Length>).IsAssignableFrom(length));
        Assert.IsTrue(typeof(IComparisonOperators<Length, Length, bool>).IsAssignableFrom(length));
        Assert.IsTrue(typeof(IEqualityOperators<Length, Length, bool>).IsAssignableFrom(length));
        Assert.IsTrue(typeof(IComparable<Length>).IsAssignableFrom(length));
        Assert.IsTrue(typeof(IEquatable<Length>).IsAssignableFrom(length));
    }

    [TestMethod]
    [Requirement("FR-CORE-009")]
    public void Sum_GenericHelperOverLength_AddsTheValues()
    {
        Length[] values = [new(12_700), new(25_400), new(-5_000)];

        Length total = Sum(values, Length.Zero);

        Assert.AreEqual(33_100L, total.Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-003")]
    [Requirement("FR-CORE-009")]
    public void Sum_GenericHelperOverLength_PropagatesOverflowFromTheOperator()
    {
        Length[] values = [new(long.MaxValue), new(1)];

        Assert.Throws<OverflowException>(() => Sum(values, Length.Zero));
    }

    [TestMethod]
    [Requirement("FR-CORE-009")]
    public void GenericOperators_ThroughInterfaceConstraints_BehaveLikeTheConcreteOperators()
    {
        Length a = new(10);
        Length b = new(4);

        Assert.AreEqual(a + b, GenericAdd(a, b));
        Assert.AreEqual(a - b, GenericSubtract(a, b));
        Assert.AreEqual(-a, GenericNegate(a));
        Assert.AreEqual(a * 3L, GenericMultiply<Length, long, Length>(a, 3L));
        Assert.IsTrue(GenericLess(b, a));
        Assert.IsFalse(GenericLess(a, b));
        Assert.IsTrue(GenericEqual(a, new Length(10)));
        Assert.IsTrue(GenericNotEqual(a, b));
    }

    [TestMethod]
    [Requirement("FR-CORE-029")]
    public void LengthUnit_Members_AreTheElevenUnitsOfTheSpec()
    {
        string[] expected =
        [
            "Emu", "Point", "Inch", "Centimeter", "Millimeter", "Pica", "Twip", "Centipoint",
            "HundredthMillimeter", "MasterUnit", "Pixel",
        ];

        CollectionAssert.AreEqual(expected, Enum.GetNames<LengthUnit>());
        LengthUnit unset = default;
        Assert.AreEqual(LengthUnit.Emu, unset);
    }

    private static T Sum<T>(IEnumerable<T> values, T seed)
        where T : IAdditionOperators<T, T, T>
    {
        T total = seed;
        foreach (T value in values)
        {
            total = total + value;
        }

        return total;
    }

    private static T GenericAdd<T>(T left, T right)
        where T : IAdditionOperators<T, T, T>
    {
        return left + right;
    }

    private static T GenericSubtract<T>(T left, T right)
        where T : ISubtractionOperators<T, T, T>
    {
        return left - right;
    }

    private static T GenericNegate<T>(T value)
        where T : IUnaryNegationOperators<T, T>
    {
        return -value;
    }

    private static TResult GenericMultiply<TSelf, TOther, TResult>(TSelf left, TOther right)
        where TSelf : IMultiplyOperators<TSelf, TOther, TResult>
    {
        return left * right;
    }

    private static bool GenericLess<T>(T left, T right)
        where T : IComparisonOperators<T, T, bool>
    {
        return left < right;
    }

    private static bool GenericEqual<T>(T left, T right)
        where T : IEqualityOperators<T, T, bool>
    {
        return left == right;
    }

    private static bool GenericNotEqual<T>(T left, T right)
        where T : IEqualityOperators<T, T, bool>
    {
        return left != right;
    }

    private static long NextEmu(Random random)
    {
        return random.Next(4) switch
        {
            0 => random.NextInt64(-1_000_000, 1_000_000),
            1 => random.NextInt64(int.MinValue, int.MaxValue),
            2 => random.NextInt64(long.MinValue / 2, long.MaxValue / 2),
            _ => random.NextInt64(long.MinValue, long.MaxValue),
        };
    }

    private static void AssertArithmetic(Int128 expected, Func<long> operation, long a, long b)
    {
        if (expected >= long.MinValue && expected <= long.MaxValue)
        {
            Assert.AreEqual((long)expected, operation(), $"a={a}, b={b}");
        }
        else
        {
            Assert.Throws<OverflowException>(() => operation());
        }
    }
}
