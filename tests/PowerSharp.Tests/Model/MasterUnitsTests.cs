// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>
/// Tests of the master-unit and eighth-point conversions of guide and legacy comment positions: EMU = round(units x 1587.5) and
/// units = round(EMU / 1587.5), half away from zero, with an exact round trip (T07.04.05, FR-DOM-175, spec 07 section 3.3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-175")]
public sealed class MasterUnitsTests
{
    [TestMethod]
    public void ToLength_EvenUnitsAreExactAndOddUnitsRoundHalfAwayFromZero()
    {
        Assert.AreEqual(0, MasterUnits.ToLength(0).Emu);
        Assert.AreEqual(3_175, MasterUnits.ToLength(2).Emu);
        Assert.AreEqual(1_588, MasterUnits.ToLength(1).Emu);
        Assert.AreEqual(-1_588, MasterUnits.ToLength(-1).Emu);
        Assert.AreEqual(4_763, MasterUnits.ToLength(3).Emu);
        Assert.AreEqual(-4_763, MasterUnits.ToLength(-3).Emu);
        Assert.AreEqual(914_400, MasterUnits.ToLength(576).Emu);
    }

    [TestMethod]
    public void FromLength_RoundsToTheNearestUnit()
    {
        Assert.AreEqual(0, MasterUnits.FromLength(new Length(0)));
        Assert.AreEqual(1, MasterUnits.FromLength(new Length(1_588)));
        Assert.AreEqual(1, MasterUnits.FromLength(new Length(1_587)));
        Assert.AreEqual(0, MasterUnits.FromLength(new Length(793)));
        Assert.AreEqual(1, MasterUnits.FromLength(new Length(794)));
        Assert.AreEqual(-1, MasterUnits.FromLength(new Length(-794)));
        Assert.AreEqual(-1, MasterUnits.FromLength(new Length(-1_588)));
        Assert.AreEqual(576, MasterUnits.FromLength(new Length(914_400)));
    }

    [TestMethod]
    public void RoundTrip_FromUnitsToLengthAndBack_IsExactForZeroToOneHundredThousandAndTheirNegatives()
    {
        for (long units = 0; units <= 100_000; units++)
        {
            Assert.AreEqual(units, MasterUnits.FromLength(MasterUnits.ToLength(units)), "units " + units);
            Assert.AreEqual(-units, MasterUnits.FromLength(MasterUnits.ToLength(-units)), "units " + -units);
        }
    }

    [TestMethod]
    public void EighthPoints_AreTheMasterUnits()
    {
        for (long units = -2_000; units <= 2_000; units++)
        {
            var length = MasterUnits.ToLength(units);
            Assert.AreEqual(length, MasterUnits.FromEighthPoints(units));
            Assert.AreEqual(units, MasterUnits.ToEighthPoints(length));
        }

        // One eighth point is 12,700 / 8 = 1,587.5 EMU; eight of them are one point.
        Assert.AreEqual(Length.EmuPerPoint, MasterUnits.FromEighthPoints(8).Emu);
        Assert.AreEqual(8, MasterUnits.ToEighthPoints(new Length(Length.EmuPerPoint)));
    }

    [TestMethod]
    public void RoundingOfLengthsBetweenUnits_IsHalfAwayFromZeroOnTheExactQuotient()
    {
        // 1,587.5 EMU is one unit; the quotient emu / 1587.5 is never exactly x.5 for whole EMU (3,175 is odd), so every length
        // rounds to the unit it is nearer to. Check all lengths around the first ten units against the definition.
        for (long emu = -16_000; emu <= 16_000; emu++)
        {
            long expected = (long)Math.Round(emu / 1_587.5, MidpointRounding.AwayFromZero);
            Assert.AreEqual(expected, MasterUnits.FromLength(new Length(emu)), "emu " + emu);
        }
    }

    [TestMethod]
    public void Points_ConvertBothCoordinates()
    {
        Point2D point = MasterUnits.ToPoint(576, -1);

        Assert.AreEqual(new Point2D(new Length(914_400), new Length(-1_588)), point);
        Assert.AreEqual((576L, -1L), MasterUnits.FromPoint(point));
        Assert.AreEqual((0L, 0L), MasterUnits.FromPoint(Point2D.Zero));
    }

    [TestMethod]
    public void ToLength_BeyondTheRangeOfAnEmuLength_Overflows()
    {
        Assert.ThrowsExactly<OverflowException>(() => MasterUnits.ToLength(long.MaxValue));
        Assert.ThrowsExactly<OverflowException>(() => MasterUnits.ToLength(long.MinValue));
    }

    [TestMethod]
    public void FromLength_OfTheExtremeLengths_DoesNotOverflow()
    {
        long max = MasterUnits.FromLength(new Length(long.MaxValue));
        long min = MasterUnits.FromLength(new Length(long.MinValue));

        Assert.IsGreaterThan(0, max);
        Assert.IsLessThan(0, min);
    }
}
