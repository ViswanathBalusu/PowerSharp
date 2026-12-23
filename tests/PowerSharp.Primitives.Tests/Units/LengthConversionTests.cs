// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LengthConversionTests
{
    private static readonly double[] s_dpis = [72, 96, 120, 144, 150, 200, 300, 600, 1200];

    private static readonly long[] s_wholeCounts = [0, 1, -1, 7, -13, 100, 1_000, -4_096, 123_456, 1_000_000, -999_999];

    private static readonly RoundingMode[] s_allModes =
    [
        RoundingMode.NearestAwayFromZero,
        RoundingMode.NearestEven,
        RoundingMode.TowardZero,
        RoundingMode.Floor,
        RoundingMode.Ceiling,
    ];

    // ---- exact round trips (FR-CORE-027, FR-CORE-028) ----

    [TestMethod]
    [Requirement("FR-CORE-020")]
    [Requirement("FR-CORE-024")]
    [Requirement("FR-CORE-027")]
    public void RoundTrip_WholeFloatingUnits_ReturnsTheOriginalValue()
    {
        foreach (long count in s_wholeCounts)
        {
            Assert.AreEqual(count * Length.EmuPerPoint, Length.FromPoints(count).Emu);
            Assert.AreEqual((double)count, Length.FromPoints(count).ToPoints());
            Assert.AreEqual(count * Length.EmuPerInch, Length.FromInches(count).Emu);
            Assert.AreEqual((double)count, Length.FromInches(count).ToInches());
            Assert.AreEqual(count * Length.EmuPerCentimeter, Length.FromCentimeters(count).Emu);
            Assert.AreEqual((double)count, Length.FromCentimeters(count).ToCentimeters());
            Assert.AreEqual(count * Length.EmuPerMillimeter, Length.FromMillimeters(count).Emu);
            Assert.AreEqual((double)count, Length.FromMillimeters(count).ToMillimeters());
            Assert.AreEqual(count * Length.EmuPerPica, Length.FromPicas(count).Emu);
            Assert.AreEqual((double)count, Length.FromPicas(count).ToPicas());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-021")]
    [Requirement("FR-CORE-026")]
    [Requirement("FR-CORE-027")]
    public void RoundTrip_WholeIntegralUnits_ReturnsTheOriginalValueForEveryMode()
    {
        foreach (long count in s_wholeCounts)
        {
            foreach (RoundingMode mode in s_allModes)
            {
                Assert.AreEqual(count, Length.FromTwips(count).ToTwips(mode));
                Assert.AreEqual(count, Length.FromCentipoints(count).ToCentipoints(mode));
                Assert.AreEqual(count, Length.FromHundredthsOfMillimeter(count).ToHundredthsOfMillimeter(mode));
            }

            Assert.AreEqual(count * Length.EmuPerTwip, Length.FromTwips(count).Emu);
            Assert.AreEqual(count * Length.EmuPerCentipoint, Length.FromCentipoints(count).Emu);
            Assert.AreEqual(count * Length.EmuPerHundredthMillimeter, Length.FromHundredthsOfMillimeter(count).Emu);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void RoundTrip_EvenMasterUnits_IsExactForEveryMode()
    {
        foreach (long count in s_wholeCounts)
        {
            // 1,587.5 EMU is not whole, but two master units are 3,175 EMU, so even counts are exact.
            long even = count * 2;
            var length = Length.FromMasterUnits(even);

            Assert.AreEqual(even * 3_175 / 2, length.Emu);
            foreach (RoundingMode mode in s_allModes)
            {
                Assert.AreEqual(even, length.ToMasterUnits(mode));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-023")]
    [Requirement("FR-CORE-028")]
    public void RoundTrip_WholePixelsAtTheNineDpis_ReturnsTheOriginalCount()
    {
        foreach (double dpi in s_dpis)
        {
            foreach (long count in s_wholeCounts)
            {
                var length = Length.FromPixels(count, dpi);

                Assert.AreEqual(count * 914_400L / (long)dpi, length.Emu, $"{count} px at {dpi} DPI");
                Assert.AreEqual((double)count, length.ToPixels(dpi), $"{count} px at {dpi} DPI");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-023")]
    public void FromPixels_DefaultDpi_Is96()
    {
        Assert.AreEqual(Length.EmuPerPixelAt96Dpi, Length.FromPixels(1).Emu);
        Assert.AreEqual(1.0, new Length(Length.EmuPerPixelAt96Dpi).ToPixels());
        Assert.AreEqual(Length.FromPixels(5, 96).Emu, Length.FromPixels(5).Emu);
    }

    // ---- rounding of double inputs (FR-CORE-020, FR-CORE-022) ----

    [TestMethod]
    [Requirement("FR-CORE-020")]
    public void From_ExactHalfEmu_RoundsAwayFromZero()
    {
        // 1/8 point = 1,587.5 EMU and 1/64 inch = 14,287.5 EMU, both exact in binary.
        Assert.AreEqual(1_588L, Length.FromPoints(0.125).Emu);
        Assert.AreEqual(-1_588L, Length.FromPoints(-0.125).Emu);
        Assert.AreEqual(1_586L, Length.FromPoints(0.1249).Emu);
        Assert.AreEqual(14_288L, Length.FromInches(1.0 / 64).Emu);
        Assert.AreEqual(-14_288L, Length.FromInches(-1.0 / 64).Emu);
        Assert.AreEqual(1L, Length.FromPixels(1, 1_828_800).Emu);
        Assert.AreEqual(-1L, Length.FromPixels(-1, 1_828_800).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-020")]
    public void From_SubEmuValues_RoundToZeroOrOne()
    {
        Assert.AreEqual(0L, Length.FromPoints(0.4 / 12_700).Emu);
        Assert.AreEqual(0L, Length.FromPoints(-0.4 / 12_700).Emu);
        Assert.AreEqual(1L, Length.FromPoints(0.6 / 12_700).Emu);
        Assert.AreEqual(-1L, Length.FromPoints(-0.6 / 12_700).Emu);
        Assert.AreEqual(0L, Length.FromPoints(0.0).Emu);
        Assert.AreEqual(0L, Length.FromPoints(-0.0).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-020")]
    public void From_FractionalValues_UseTheExactConstants()
    {
        Assert.AreEqual(Length.EmuPerPoint * 3 / 2, Length.FromPoints(1.5).Emu);
        Assert.AreEqual(457_200L, Length.FromInches(0.5).Emu);
        Assert.AreEqual(180_000L, Length.FromCentimeters(0.5).Emu);
        Assert.AreEqual(18_000L, Length.FromMillimeters(0.5).Emu);
        Assert.AreEqual(76_200L, Length.FromPicas(0.5).Emu);
        Assert.AreEqual(914_400L, Length.FromMillimeters(25.4).Emu);
        Assert.AreEqual(914_400L, Length.FromCentimeters(2.54).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-022")]
    public void FromMasterUnits_OddCount_RoundsTheHalfEmuAwayFromZero()
    {
        Assert.AreEqual(1_588L, Length.FromMasterUnits(1).Emu);
        Assert.AreEqual(-1_588L, Length.FromMasterUnits(-1).Emu);
        Assert.AreEqual(3_175L, Length.FromMasterUnits(2).Emu);
        Assert.AreEqual(4_763L, Length.FromMasterUnits(3).Emu);
        Assert.AreEqual(-4_763L, Length.FromMasterUnits(-3).Emu);
        Assert.AreEqual(914_400L, Length.FromMasterUnits(576).Emu);
        Assert.AreEqual(0L, Length.FromMasterUnits(0).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-022")]
    public void FromMasterUnits_LargeCount_DoesNotOverflowInTheIntermediate()
    {
        // 5,809,421,619,000,000 x 1,587.5 is below the long range, but x 3,175 is 1.8e19 (above it).
        long units = 5_809_421_619_000_000;

        Assert.AreEqual((long)((BigInteger)units * 3_175 / 2), Length.FromMasterUnits(units).Emu);
        Assert.Throws<OverflowException>(() => Length.FromMasterUnits(long.MaxValue));
        Assert.Throws<OverflowException>(() => Length.FromMasterUnits(long.MinValue));
    }

    [TestMethod]
    [Requirement("FR-CORE-021")]
    public void FromIntegralUnits_PastTheLongRange_ThrowsOverflowException()
    {
        Assert.Throws<OverflowException>(() => Length.FromTwips(long.MaxValue));
        Assert.Throws<OverflowException>(() => Length.FromTwips(long.MinValue));
        Assert.Throws<OverflowException>(() => Length.FromCentipoints(long.MaxValue / 100));
        Assert.Throws<OverflowException>(() => Length.FromHundredthsOfMillimeter((long.MaxValue / 360) + 1));
        Assert.AreEqual((long.MaxValue / 360) * 360, Length.FromHundredthsOfMillimeter(long.MaxValue / 360).Emu);
    }

    // ---- invalid inputs ----

    [TestMethod]
    [Requirement("FR-CORE-020")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(1e300)]
    [DataRow(-1e300)]
    [DataRow(double.MaxValue)]
    public void From_NonFiniteOrHugeValue_ThrowsArgumentOutOfRangeException(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromPoints(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromInches(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromCentimeters(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromMillimeters(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromPicas(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromPixels(value));
        foreach (LengthUnit unit in Enum.GetValues<LengthUnit>())
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(value, unit));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-020")]
    public void From_ResultAtTheLongBoundary_IsAcceptedBelowAndRejectedAbove()
    {
        // 9.0e18 EMU is below 2^63 (9.22e18); 9.3e18 is above.
        Assert.AreEqual(9_000_000_000_000_000_000L, Length.From(9e18, LengthUnit.Emu).Emu);
        Assert.AreEqual(-9_000_000_000_000_000_000L, Length.From(-9e18, LengthUnit.Emu).Emu);
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(9.3e18, LengthUnit.Emu));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(-9.3e18, LengthUnit.Emu));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(9_223_372_036_854_775_808.0, LengthUnit.Emu));
        Assert.AreEqual(long.MinValue, Length.From(-9_223_372_036_854_775_808.0, LengthUnit.Emu).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-023")]
    [DataRow(0.0)]
    [DataRow(-96.0)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void Pixels_InvalidDpi_ThrowsArgumentOutOfRangeException(double dpi)
    {
        Length length = new(Length.EmuPerInch);

        Assert.Throws<ArgumentOutOfRangeException>(() => Length.FromPixels(1, dpi));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToPixels(dpi));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(1, LengthUnit.Pixel, dpi));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.To(LengthUnit.Pixel, dpi));
    }

    [TestMethod]
    [Requirement("FR-CORE-029")]
    public void Dpi_ForUnitsThatDoNotUseIt_IsIgnored()
    {
        Assert.AreEqual(Length.EmuPerPoint, Length.From(1, LengthUnit.Point, double.NaN).Emu);
        Assert.AreEqual(1.0, new Length(Length.EmuPerPoint).To(LengthUnit.Point, 0));
    }

    // ---- To* in floating-point units (FR-CORE-024) ----

    [TestMethod]
    [Requirement("FR-CORE-024")]
    public void To_FloatingUnits_AreEmuDividedByTheConstant()
    {
        Length length = new(1_000_003);

        Assert.AreEqual(1_000_003 / 12_700.0, length.ToPoints());
        Assert.AreEqual(1_000_003 / 914_400.0, length.ToInches());
        Assert.AreEqual(1_000_003 / 360_000.0, length.ToCentimeters());
        Assert.AreEqual(1_000_003 / 36_000.0, length.ToMillimeters());
        Assert.AreEqual(1_000_003 / 152_400.0, length.ToPicas());
        Assert.AreEqual(1_000_003 / 9_525.0, length.ToPixels());
        Assert.AreEqual(1_000_003 * 300.0 / 914_400.0, length.ToPixels(300));
    }

    // ---- ToPagePoints (FR-CORE-025) ----

    [TestMethod]
    [Requirement("FR-CORE-025")]
    public void ToPagePoints_AnyEmu_IsTheSingleRoundingOfTheDoubleQuotient()
    {
        Random random = TestRandom.Create();
        List<long> values = [0, 1, -1, 12_700, 914_400, 1_588, long.MaxValue, long.MinValue, 27_273_042_316_900, -27_273_042_329_600];
        for (int i = 0; i < 10_000; i++)
        {
            values.Add(random.NextInt64(-100_000_000, 100_000_000));
            values.Add(random.NextInt64(long.MinValue, long.MaxValue));
        }

        foreach (long emu in values)
        {
            float expected = (float)(emu / 12_700.0);

            Assert.AreEqual(
                BitConverter.SingleToInt32Bits(expected),
                BitConverter.SingleToInt32Bits(new Length(emu).ToPagePoints()),
                $"{emu} EMU");
        }

        Assert.AreEqual(1.0f, new Length(12_700).ToPagePoints());
        Assert.AreEqual(72.0f, new Length(914_400).ToPagePoints());
        Assert.AreEqual(-0.5f, new Length(-6_350).ToPagePoints());
    }

    // ---- To* in integral units with rounding modes (FR-CORE-026) ----

    [TestMethod]
    [Requirement("FR-CORE-026")]
    [DataRow(180L, 1L, 0L, 0L, 0L, 1L, DisplayName = "+0.5")]
    [DataRow(-180L, -1L, 0L, 0L, -1L, 0L, DisplayName = "-0.5")]
    [DataRow(540L, 2L, 2L, 1L, 1L, 2L, DisplayName = "+1.5")]
    [DataRow(-540L, -2L, -2L, -1L, -2L, -1L, DisplayName = "-1.5")]
    [DataRow(900L, 3L, 2L, 2L, 2L, 3L, DisplayName = "+2.5")]
    [DataRow(-900L, -3L, -2L, -2L, -3L, -2L, DisplayName = "-2.5")]
    [DataRow(100L, 0L, 0L, 0L, 0L, 1L, DisplayName = "+0.28")]
    [DataRow(260L, 1L, 1L, 0L, 0L, 1L, DisplayName = "+0.72")]
    [DataRow(-100L, 0L, 0L, 0L, -1L, 0L, DisplayName = "-0.28")]
    [DataRow(-260L, -1L, -1L, 0L, -1L, 0L, DisplayName = "-0.72")]
    [DataRow(720L, 2L, 2L, 2L, 2L, 2L, DisplayName = "+2 exact")]
    [DataRow(-720L, -2L, -2L, -2L, -2L, -2L, DisplayName = "-2 exact")]
    public void ToHundredthsOfMillimeter_EveryMode_RoundsPositiveAndNegativeHalvesAsDocumented(
        long emu,
        long away,
        long even,
        long toward,
        long floor,
        long ceiling)
    {
        Length length = new(emu);

        Assert.AreEqual(away, length.ToHundredthsOfMillimeter());
        Assert.AreEqual(away, length.ToHundredthsOfMillimeter(RoundingMode.NearestAwayFromZero));
        Assert.AreEqual(even, length.ToHundredthsOfMillimeter(RoundingMode.NearestEven));
        Assert.AreEqual(toward, length.ToHundredthsOfMillimeter(RoundingMode.TowardZero));
        Assert.AreEqual(floor, length.ToHundredthsOfMillimeter(RoundingMode.Floor));
        Assert.AreEqual(ceiling, length.ToHundredthsOfMillimeter(RoundingMode.Ceiling));
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToTwipsAndCentipoints_NearStatesOfTheHalf_RoundToTheNearerNeighbour()
    {
        // 635 EMU per twip: 317 is 0.4992 twip, 318 is 0.5008 twip.
        Assert.AreEqual(0L, new Length(317).ToTwips());
        Assert.AreEqual(1L, new Length(318).ToTwips());
        Assert.AreEqual(0L, new Length(-317).ToTwips());
        Assert.AreEqual(-1L, new Length(-318).ToTwips());
        Assert.AreEqual(0L, new Length(317).ToTwips(RoundingMode.NearestEven));
        Assert.AreEqual(1L, new Length(318).ToTwips(RoundingMode.NearestEven));
        Assert.AreEqual(0L, new Length(634).ToTwips(RoundingMode.TowardZero));
        Assert.AreEqual(1L, new Length(634).ToTwips(RoundingMode.Ceiling));
        Assert.AreEqual(-1L, new Length(-1).ToTwips(RoundingMode.Floor));

        // 127 EMU per centipoint: 63 is below the half, 64 is above.
        Assert.AreEqual(0L, new Length(63).ToCentipoints());
        Assert.AreEqual(1L, new Length(64).ToCentipoints());
        Assert.AreEqual(-1L, new Length(-64).ToCentipoints());
    }

    [TestMethod]
    [Requirement("FR-CORE-022")]
    [Requirement("FR-CORE-026")]
    public void ToMasterUnits_EveryMode_MatchesTheExactQuotient()
    {
        // emu / 1,587.5 = emu x 2 / 3,175 is never an exact half (3,175 is odd), so the nearest modes agree.
        Assert.AreEqual(1L, new Length(1_588).ToMasterUnits());
        Assert.AreEqual(1L, new Length(1_588).ToMasterUnits(RoundingMode.NearestEven));
        Assert.AreEqual(1L, new Length(1_587).ToMasterUnits());
        Assert.AreEqual(2L, new Length(1_588).ToMasterUnits(RoundingMode.Ceiling));
        Assert.AreEqual(1L, new Length(1_588).ToMasterUnits(RoundingMode.Floor));
        Assert.AreEqual(1L, new Length(1_588).ToMasterUnits(RoundingMode.TowardZero));
        Assert.AreEqual(-2L, new Length(-1_588).ToMasterUnits(RoundingMode.Floor));
        Assert.AreEqual(-1L, new Length(-1_588).ToMasterUnits(RoundingMode.Ceiling));
        Assert.AreEqual(576L, new Length(Length.EmuPerInch).ToMasterUnits());
        Assert.AreEqual(0L, new Length(793).ToMasterUnits());
        Assert.AreEqual(1L, new Length(794).ToMasterUnits());
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToMasterUnits_ExtremeEmu_DoesNotOverflowTheIntermediate()
    {
        foreach (long emu in new[] { long.MaxValue, long.MinValue, long.MaxValue - 1, long.MinValue + 1 })
        {
            foreach (RoundingMode mode in s_allModes)
            {
                Assert.AreEqual(
                    (long)ReferenceDivide((BigInteger)emu * 2, 3_175, mode),
                    new Length(emu).ToMasterUnits(mode),
                    $"{emu} EMU, {mode}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToIntegralUnits_RandomEmu_MatchTheBigIntegerReferenceForEveryMode()
    {
        Random random = TestRandom.Create();
        for (int i = 0; i < 5_000; i++)
        {
            long emu = i % 2 == 0 ? random.NextInt64(-1_000_000, 1_000_000) : random.NextInt64(long.MinValue, long.MaxValue);
            Length length = new(emu);

            foreach (RoundingMode mode in s_allModes)
            {
                Assert.AreEqual((long)ReferenceDivide(emu, 635, mode), length.ToTwips(mode), $"twips {emu} {mode}");
                Assert.AreEqual((long)ReferenceDivide(emu, 127, mode), length.ToCentipoints(mode), $"centipoints {emu} {mode}");
                Assert.AreEqual((long)ReferenceDivide(emu, 360, mode), length.ToHundredthsOfMillimeter(mode), $"hundredths {emu} {mode}");
                Assert.AreEqual((long)ReferenceDivide((BigInteger)emu * 2, 3_175, mode), length.ToMasterUnits(mode), $"master {emu} {mode}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-026")]
    public void ToIntegralUnits_UndefinedRoundingMode_ThrowsArgumentOutOfRangeException()
    {
        Length length = new(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToTwips((RoundingMode)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToCentipoints((RoundingMode)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToHundredthsOfMillimeter((RoundingMode)5));
        Assert.Throws<ArgumentOutOfRangeException>(() => length.ToMasterUnits((RoundingMode)99));
    }

    // ---- From(value, unit, dpi) and To(unit, dpi) (FR-CORE-029) ----

    [TestMethod]
    [Requirement("FR-CORE-029")]
    public void FromAndTo_EveryUnit_AgreeWithTheUnitSpecificMethods()
    {
        const double Value = 12.375;

        Assert.AreEqual(Length.FromPoints(Value), Length.From(Value, LengthUnit.Point));
        Assert.AreEqual(Length.FromInches(Value), Length.From(Value, LengthUnit.Inch));
        Assert.AreEqual(Length.FromCentimeters(Value), Length.From(Value, LengthUnit.Centimeter));
        Assert.AreEqual(Length.FromMillimeters(Value), Length.From(Value, LengthUnit.Millimeter));
        Assert.AreEqual(Length.FromPicas(Value), Length.From(Value, LengthUnit.Pica));
        Assert.AreEqual(Length.FromPixels(Value, 150), Length.From(Value, LengthUnit.Pixel, 150));
        Assert.AreEqual(Length.FromPixels(Value), Length.From(Value, LengthUnit.Pixel));
        Assert.AreEqual(new Length(12), Length.From(Value, LengthUnit.Emu));
        Assert.AreEqual(new Length(13), Length.From(12.5, LengthUnit.Emu));

        // The integral units agree for whole values.
        Assert.AreEqual(Length.FromTwips(40), Length.From(40, LengthUnit.Twip));
        Assert.AreEqual(Length.FromCentipoints(-40), Length.From(-40, LengthUnit.Centipoint));
        Assert.AreEqual(Length.FromHundredthsOfMillimeter(41), Length.From(41, LengthUnit.HundredthMillimeter));
        Assert.AreEqual(Length.FromMasterUnits(7), Length.From(7, LengthUnit.MasterUnit));
        Assert.AreEqual(Length.FromMasterUnits(-7), Length.From(-7, LengthUnit.MasterUnit));

        Length length = new(1_234_567);
        Assert.AreEqual(1_234_567.0, length.To(LengthUnit.Emu));
        Assert.AreEqual(length.ToPoints(), length.To(LengthUnit.Point));
        Assert.AreEqual(length.ToInches(), length.To(LengthUnit.Inch));
        Assert.AreEqual(length.ToCentimeters(), length.To(LengthUnit.Centimeter));
        Assert.AreEqual(length.ToMillimeters(), length.To(LengthUnit.Millimeter));
        Assert.AreEqual(length.ToPicas(), length.To(LengthUnit.Pica));
        Assert.AreEqual(length.ToPixels(), length.To(LengthUnit.Pixel));
        Assert.AreEqual(length.ToPixels(300), length.To(LengthUnit.Pixel, 300));
        Assert.AreEqual(1_234_567 / 635.0, length.To(LengthUnit.Twip));
        Assert.AreEqual(1_234_567 / 127.0, length.To(LengthUnit.Centipoint));
        Assert.AreEqual(1_234_567 / 360.0, length.To(LengthUnit.HundredthMillimeter));
        Assert.AreEqual(1_234_567 / 1_587.5, length.To(LengthUnit.MasterUnit));
    }

    [TestMethod]
    [Requirement("FR-CORE-029")]
    public void FromAndTo_EveryUnit_RoundTripWholeValues()
    {
        foreach (LengthUnit unit in Enum.GetValues<LengthUnit>())
        {
            foreach (long count in new long[] { 0, 1, -1, 96, 4_000, -123_456 })
            {
                if (unit == LengthUnit.MasterUnit && count % 2 != 0)
                {
                    // An odd count of master units is a half EMU and cannot round-trip.
                    continue;
                }

                double dpi = unit == LengthUnit.Pixel ? 300 : 96;
                var length = Length.From(count, unit, dpi);

                Assert.AreEqual((double)count, length.To(unit, dpi), $"{unit} {count}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-029")]
    public void FromAndTo_UndefinedUnit_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(1, (LengthUnit)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(1, (LengthUnit)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(1).To((LengthUnit)99));
    }

    // ---- the coordinate bounds (TR-CORE-003) ----

    [TestMethod]
    [Requirement("TR-CORE-003")]
    public void EveryUnit_ConvertsAtBothCoordinateBoundsAndOneUnitBeyond()
    {
        // The EMU of one unit, written here as numbers; a pixel at 96 DPI is 914,400 / 96.
        (LengthUnit Unit, double Emu)[] units =
        [
            (LengthUnit.Emu, 1), (LengthUnit.Point, 12_700), (LengthUnit.Inch, 914_400), (LengthUnit.Centimeter, 360_000), (LengthUnit.Millimeter, 36_000),
            (LengthUnit.Pica, 152_400), (LengthUnit.Pixel, 9_525), (LengthUnit.Twip, 635), (LengthUnit.Centipoint, 127),
            (LengthUnit.HundredthMillimeter, 360), (LengthUnit.MasterUnit, 1_587.5),
        ];
        CollectionAssert.AreEquivalent(Enum.GetValues<LengthUnit>(), units.Select(static unit => unit.Unit).ToArray());

        foreach (long bound in new[] { -27_273_042_329_600L, 27_273_042_316_900L })
        {
            foreach ((LengthUnit unit, double emu) in units)
            {
                double atBound = bound / emu;
                foreach (double value in new[] { atBound, atBound + Math.Sign(bound) })
                {
                    var length = Length.From(value, unit);

                    Assert.AreEqual(value * emu, length.Emu, 1.0, $"{unit} {value}");
                    Assert.AreEqual(value, length.To(unit), 1.0 / emu, $"{unit} {value}");
                }
            }
        }
    }
    // ---- multiplication and division by double (FR-CORE-004) ----

    [TestMethod]
    [Requirement("FR-CORE-004")]
    public void Multiply_ByDouble_RoundsToNearestEmuAwayFromZero()
    {
        Assert.AreEqual(3L, (new Length(10) * 0.25).Emu);
        Assert.AreEqual(-3L, (new Length(-10) * 0.25).Emu);
        Assert.AreEqual(3L, (new Length(-10) * -0.25).Emu);
        Assert.AreEqual(2L, (new Length(10) * 0.2).Emu);
        Assert.AreEqual(150L, (new Length(100) * 1.5).Emu);
        Assert.AreEqual(0L, (new Length(1) * 0.25).Emu);
        Assert.AreEqual(1L, (new Length(1) * 0.5).Emu);
        Assert.AreEqual(-1L, (new Length(1) * -0.5).Emu);
        Assert.AreEqual(0L, (new Length(123) * 0.0).Emu);
        Assert.AreEqual(914_400L, (new Length(914_400) * 1.0).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-004")]
    public void Divide_ByDouble_RoundsToNearestEmuAwayFromZero()
    {
        Assert.AreEqual(3L, (new Length(10) / 4.0).Emu);
        Assert.AreEqual(-3L, (new Length(-10) / 4.0).Emu);
        Assert.AreEqual(3L, (new Length(-10) / -4.0).Emu);
        Assert.AreEqual(5L, (new Length(10) / 2.0).Emu);
        Assert.AreEqual(1L, (new Length(1) / 2.0).Emu);
        Assert.AreEqual(0L, (new Length(1) / 4.0).Emu);
        Assert.AreEqual(20L, (new Length(10) / 0.5).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-004")]
    public void MultiplyAndDivide_ByIntegerLiteral_KeepTheCheckedIntegerOperator()
    {
        Length length = new(Length.EmuPerInch);

        Assert.AreEqual(2 * Length.EmuPerInch, (length * 2).Emu);
        Assert.Throws<OverflowException>(() => new Length(long.MaxValue) * 2);
    }

    [TestMethod]
    [Requirement("FR-CORE-004")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void MultiplyAndDivide_ByNonFiniteFactor_ThrowsArgumentOutOfRangeException(double factor)
    {
        Length length = new(10);

        Assert.Throws<ArgumentOutOfRangeException>(() => length * factor);
        Assert.Throws<ArgumentOutOfRangeException>(() => length / factor);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(0) * factor);
    }

    [TestMethod]
    [Requirement("FR-CORE-004")]
    public void MultiplyAndDivide_ResultOutsideTheLongRange_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(long.MaxValue / 2) * 3.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(long.MinValue / 2) * 3.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(long.MaxValue / 2) / 0.1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(1) * 1e300 * 1e300);
        Assert.AreEqual(9_000_000_000_000_000_000L, (new Length(3_000_000_000_000_000_000) * 3.0).Emu);
    }

    [TestMethod]
    [Requirement("FR-CORE-004")]
    public void Divide_ByZero_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(10) / 0.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(10) / -0.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Length(0) / 0.0);
    }

    [TestMethod]
    [Requirement("FR-CORE-004")]
    [Requirement("FR-CORE-009")]
    public void GenericMath_MultiplyAndDivideByDouble_AreAvailableThroughTheInterfaces()
    {
        Assert.AreEqual(new Length(30), Scale<Length>(new Length(10), 3.0));
        Assert.AreEqual(new Length(5), Shrink<Length>(new Length(10), 2.0));
    }

    private static T Scale<T>(T value, double factor)
        where T : IMultiplyOperators<T, double, T>
    {
        return value * factor;
    }

    private static T Shrink<T>(T value, double divisor)
        where T : IDivisionOperators<T, double, T>
    {
        return value / divisor;
    }

    /// <summary>An independent reference for integer division by a positive divisor with every rounding mode.</summary>
    private static BigInteger ReferenceDivide(BigInteger numerator, BigInteger denominator, RoundingMode mode)
    {
        var floor = BigInteger.Divide(numerator - (((numerator % denominator) + denominator) % denominator), denominator);
        BigInteger fraction = numerator - (floor * denominator);
        if (fraction.IsZero)
        {
            return floor;
        }

        BigInteger ceiling = floor + 1;
        switch (mode)
        {
            case RoundingMode.Floor:
                return floor;
            case RoundingMode.Ceiling:
                return ceiling;
            case RoundingMode.TowardZero:
                return numerator.Sign >= 0 ? floor : ceiling;
            default:
                BigInteger twice = fraction * 2;
                if (twice < denominator)
                {
                    return floor;
                }

                if (twice > denominator)
                {
                    return ceiling;
                }

                if (mode == RoundingMode.NearestEven)
                {
                    return floor.IsEven ? floor : ceiling;
                }

                return numerator.Sign >= 0 ? ceiling : floor;
        }
    }
}
