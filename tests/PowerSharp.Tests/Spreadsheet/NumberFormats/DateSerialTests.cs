// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>Tests of the date systems and serial conversions (T16.24.05, FR-CHM-365, FR-CHM-276, spec 16 section 6.14).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DateSerialTests
{
    private const long TicksPerDay = 864_000_000_000L;

    // ---- Limits ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void GetSerialLimit_GivesTheExclusiveLimitOfEachSystem()
    {
        Assert.AreEqual(2_958_466d, DateSerial.GetSerialLimit(DateSystem.Excel1900));
        Assert.AreEqual(2_957_004d, DateSerial.GetSerialLimit(DateSystem.Excel1904));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.GetSerialLimit((DateSystem)7));
    }

    // ---- The 1900 system ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [DataRow(0d, 1900, 1, 0)]
    [DataRow(1d, 1900, 1, 1)]
    [DataRow(2d, 1900, 1, 2)]
    [DataRow(31d, 1900, 1, 31)]
    [DataRow(32d, 1900, 2, 1)]
    [DataRow(59d, 1900, 2, 28)]
    [DataRow(60d, 1900, 2, 29)]
    [DataRow(61d, 1900, 3, 1)]
    [DataRow(62d, 1900, 3, 2)]
    [DataRow(366d, 1900, 12, 31)]
    [DataRow(367d, 1901, 1, 1)]
    [DataRow(25569d, 1970, 1, 1)]
    [DataRow(36526d, 2000, 1, 1)]
    [DataRow(36585d, 2000, 2, 29)]
    [DataRow(44927d, 2023, 1, 1)]
    [DataRow(45658d, 2025, 1, 1)]
    [DataRow(2_958_465d, 9999, 12, 31)]
    public void TryGetParts_In1900System_ReproducesExcelsCalendar(double serial, int year, int month, int day)
    {
        Assert.IsTrue(DateSerial.TryGetParts(serial, DateSystem.Excel1900, out SerialDateParts parts));

        Assert.AreEqual(new SerialDateParts(year, month, day, 0, 0, 0, 0), parts);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryToDateTime_1900SerialZeroAndSixty_HaveNoDate()
    {
        Assert.IsFalse(DateSerial.TryToDateTime(0, DateSystem.Excel1900, out DateTime zero));
        Assert.AreEqual(default, zero);
        Assert.IsFalse(DateSerial.TryToDateTime(0.5, DateSystem.Excel1900, out _));
        Assert.IsFalse(DateSerial.TryToDateTime(60, DateSystem.Excel1900, out _));
        Assert.IsFalse(DateSerial.TryToDateTime(60.75, DateSystem.Excel1900, out _));
        Assert.IsFalse(DateSerial.TryToDateOnly(0, DateSystem.Excel1900, out DateOnly none));
        Assert.AreEqual(default, none);
        Assert.IsFalse(DateSerial.TryToDateOnly(60.5, DateSystem.Excel1900, out _));
        Assert.IsTrue(DateSerial.TryToDateTime(59, DateSystem.Excel1900, out DateTime feb28));
        Assert.AreEqual(new DateTime(1900, 2, 28), feb28);
        Assert.IsTrue(DateSerial.TryToDateTime(61, DateSystem.Excel1900, out DateTime mar1));
        Assert.AreEqual(new DateTime(1900, 3, 1), mar1);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryGetParts_FictitiousDaysKeepTheirTimeOfDay()
    {
        Assert.IsTrue(DateSerial.TryGetParts(0.5, DateSystem.Excel1900, out SerialDateParts zero));
        Assert.AreEqual(new SerialDateParts(1900, 1, 0, 12, 0, 0, 0), zero);
        Assert.IsTrue(DateSerial.TryGetParts(60.75, DateSystem.Excel1900, out SerialDateParts sixty));
        Assert.AreEqual(new SerialDateParts(1900, 2, 29, 18, 0, 0, 0), sixty);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void Serial1900_LastDayIsNineThousandNineHundredNinetyNineDecember31()
    {
        Assert.IsTrue(DateSerial.TryToDateOnly(2_958_465, DateSystem.Excel1900, out DateOnly last));
        Assert.AreEqual(new DateOnly(9999, 12, 31), last);
        Assert.IsFalse(DateSerial.TryToDateOnly(2_958_466, DateSystem.Excel1900, out _));
        Assert.IsFalse(DateSerial.TryGetParts(2_958_466, DateSystem.Excel1900, out _));
        Assert.IsFalse(DateSerial.TryToDateTime(2_958_466, DateSystem.Excel1900, out _));
        Assert.AreEqual(2_958_465d, DateSerial.FromDateOnly(new DateOnly(9999, 12, 31), DateSystem.Excel1900));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void FromDateOnly_In1900System_CountsFromTheRightAnchorOnEachSideOfTheLeapDayBug()
    {
        Assert.AreEqual(1d, DateSerial.FromDateOnly(new DateOnly(1900, 1, 1), DateSystem.Excel1900));
        Assert.AreEqual(59d, DateSerial.FromDateOnly(new DateOnly(1900, 2, 28), DateSystem.Excel1900));
        Assert.AreEqual(61d, DateSerial.FromDateOnly(new DateOnly(1900, 3, 1), DateSystem.Excel1900));
        Assert.AreEqual(367d, DateSerial.FromDateOnly(new DateOnly(1901, 1, 1), DateSystem.Excel1900));
        Assert.AreEqual(44927d, DateSerial.FromDateOnly(new DateOnly(2023, 1, 1), DateSystem.Excel1900));
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void FromDateOnly_BeforeTheSystemStarts_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateOnly(new DateOnly(1899, 12, 31), DateSystem.Excel1900));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateOnly(new DateOnly(1899, 12, 30), DateSystem.Excel1900));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateOnly(DateOnly.MinValue, DateSystem.Excel1900));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateOnly(new DateOnly(1903, 12, 31), DateSystem.Excel1904));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateOnly(DateOnly.MinValue, DateSystem.Excel1904));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateTime(new DateTime(1899, 12, 31, 23, 59, 59), DateSystem.Excel1900));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateTime(DateTime.MinValue, DateSystem.Excel1900));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateTime(new DateTime(1903, 12, 31, 12, 0, 0), DateSystem.Excel1904));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateOnly(new DateOnly(2000, 1, 1), (DateSystem)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateSerial.FromDateTime(new DateTime(2000, 1, 1), (DateSystem)9));
    }

    // ---- The 1904 system ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [DataRow(0d, 1904, 1, 1)]
    [DataRow(1d, 1904, 1, 2)]
    [DataRow(58d, 1904, 2, 28)]
    [DataRow(59d, 1904, 2, 29)]
    [DataRow(60d, 1904, 3, 1)]
    [DataRow(61d, 1904, 3, 2)]
    [DataRow(1461d, 1908, 1, 1)]
    [DataRow(43464d, 2022, 12, 31)]
    [DataRow(2_957_003d, 9999, 12, 31)]
    public void TryGetParts_In1904System_CountsFromTheFirstOfJanuary1904(double serial, int year, int month, int day)
    {
        Assert.IsTrue(DateSerial.TryGetParts(serial, DateSystem.Excel1904, out SerialDateParts parts));

        Assert.AreEqual(new SerialDateParts(year, month, day, 0, 0, 0, 0), parts);
        Assert.IsTrue(DateSerial.TryToDateTime(serial, DateSystem.Excel1904, out DateTime value));
        Assert.AreEqual(new DateTime(year, month, day), value);
        Assert.AreEqual(serial, DateSerial.FromDateOnly(new DateOnly(year, month, day), DateSystem.Excel1904));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void Serial1904_LimitsAndNegativeZero()
    {
        Assert.IsFalse(DateSerial.TryGetParts(2_957_004, DateSystem.Excel1904, out _));
        Assert.IsFalse(DateSerial.TryToDateOnly(2_957_004, DateSystem.Excel1904, out _));
        Assert.IsTrue(DateSerial.TryToDateOnly(-0.0, DateSystem.Excel1904, out DateOnly start));
        Assert.AreEqual(new DateOnly(1904, 1, 1), start);
        Assert.IsFalse(DateSerial.TryToDateOnly(-1, DateSystem.Excel1904, out _));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void BothSystems_DifferByThe1462DaysBetween1900And1904()
    {
        var checkedDates = new List<DateOnly>
        {
            new(1904, 1, 1), new(1904, 2, 28), new(1904, 2, 29), new(1904, 3, 1), new(1999, 12, 31), new(2000, 2, 29),
            new(2024, 2, 29), new(9999, 12, 31),
        };
        for (DateOnly d = new(1904, 1, 1); d < new DateOnly(9999, 12, 31); d = d.AddDays(37))
        {
            checkedDates.Add(d);
        }

        foreach (DateOnly date in checkedDates)
        {
            double serial1900 = DateSerial.FromDateOnly(date, DateSystem.Excel1900);
            double serial1904 = DateSerial.FromDateOnly(date, DateSystem.Excel1904);
            Assert.AreEqual(1462d, serial1900 - serial1904, date.ToString("O", CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(1462d, DateSerial.FromDateOnly(new DateOnly(1904, 1, 1), DateSystem.Excel1900));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void EveryDayOfBothSystems_ConvertsToADateAndBack()
    {
        DateOnly previous = default;
        for (int serial = 1; serial < 2_958_466; serial++)
        {
            if (serial == 60)
            {
                continue;
            }

            // The loops build no message unless they fail: they run six million iterations.
            if (!DateSerial.TryToDateOnly(serial, DateSystem.Excel1900, out DateOnly date)
                || (serial > 1 && serial != 61 && previous.AddDays(1) != date)
                || DateSerial.FromDateOnly(date, DateSystem.Excel1900) != serial)
            {
                Assert.Fail("1900 serial " + serial.ToString(CultureInfo.InvariantCulture) + " does not convert to a date and back.");
            }

            previous = date;
        }

        for (int serial = 0; serial < 2_957_004; serial++)
        {
            if (!DateSerial.TryToDateOnly(serial, DateSystem.Excel1904, out DateOnly date)
                || DateSerial.FromDateOnly(date, DateSystem.Excel1904) != serial
                || DateSerial.FromDateOnly(date, DateSystem.Excel1900) != serial + 1462d)
            {
                Assert.Fail("1904 serial " + serial.ToString(CultureInfo.InvariantCulture) + " does not convert to a date and back.");
            }
        }
    }

    // ---- Invalid serials ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [DataRow(-1d)]
    [DataRow(-0.0000001)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(double.MaxValue)]
    [DataRow(3_000_000d)]
    public void TryMethods_InvalidSerial_ReturnFalseInBothSystems(double serial)
    {
        foreach (DateSystem system in new[] { DateSystem.Excel1900, DateSystem.Excel1904 })
        {
            Assert.IsFalse(DateSerial.TryGetParts(serial, system, out SerialDateParts parts));
            Assert.AreEqual(default, parts);
            Assert.IsFalse(DateSerial.TryToDateTime(serial, system, out DateTime value));
            Assert.AreEqual(default, value);
            Assert.IsFalse(DateSerial.TryToDateOnly(serial, system, out DateOnly date));
            Assert.AreEqual(default, date);
            Assert.IsFalse(DateSerial.TryGetWeekday(serial, system, out int weekday));
            Assert.AreEqual(0, weekday);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryMethods_UndefinedSystem_ReturnFalse()
    {
        Assert.IsFalse(DateSerial.TryGetParts(100, (DateSystem)5, out _));
        Assert.IsFalse(DateSerial.TryToDateTime(100, (DateSystem)5, out _));
        Assert.IsFalse(DateSerial.TryToDateOnly(100, (DateSystem)5, out _));
        Assert.IsFalse(DateSerial.TryGetWeekday(100, (DateSystem)5, out _));
    }

    // ---- Times of day ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [DataRow(0.5, 12, 0, 0, 0)]
    [DataRow(0.25, 6, 0, 0, 0)]
    [DataRow(0.75, 18, 0, 0, 0)]
    [DataRow(0.041666666666666664, 1, 0, 0, 0)]
    [DataRow(0.5 + (1d / 86400d), 12, 0, 1, 0)]
    [DataRow(0.999988425925926, 23, 59, 59, 0)]
    public void TryGetParts_TimeOfDay_RoundsToTheMillisecond(double fraction, int hour, int minute, int second, int millisecond)
    {
        Assert.IsTrue(DateSerial.TryGetParts(45000 + fraction, DateSystem.Excel1900, out SerialDateParts parts));

        Assert.AreEqual(new SerialDateParts(2023, 3, 15, hour, minute, second, millisecond), parts);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryGetParts_FractionOfAMillisecond_RoundsHalfAwayFromZero()
    {
        // 0.6 ms and 0.4 ms of a day are far from the tie, so the double error does not matter.
        double sixTenths = 0.6 / 86_400_000d;
        double fourTenths = 0.4 / 86_400_000d;

        Assert.IsTrue(DateSerial.TryGetParts(1 + sixTenths, DateSystem.Excel1904, out SerialDateParts up));
        Assert.IsTrue(DateSerial.TryGetParts(1 + fourTenths, DateSystem.Excel1904, out SerialDateParts down));
        Assert.AreEqual(1, up.Millisecond);
        Assert.AreEqual(0, down.Millisecond);

        // 3/2048 of a day is exactly 126,562.5 ms in binary arithmetic: a true tie, rounded away from zero (not to even).
        Assert.IsTrue(DateSerial.TryGetParts(3d / 2048d, DateSystem.Excel1904, out SerialDateParts tie));
        Assert.AreEqual(new SerialDateParts(1904, 1, 1, 0, 2, 6, 563), tie);
        Assert.IsTrue(DateSerial.TryGetParts(1d / 2048d, DateSystem.Excel1904, out SerialDateParts evenTie));
        Assert.AreEqual(new SerialDateParts(1904, 1, 1, 0, 0, 42, 188), evenTie);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryGetParts_RoundingToMidnight_CarriesIntoTheNextDay()
    {
        Assert.IsTrue(DateSerial.TryGetParts(45000.9999999999, DateSystem.Excel1900, out SerialDateParts parts));
        Assert.AreEqual(new SerialDateParts(2023, 3, 16, 0, 0, 0, 0), parts);
        Assert.IsTrue(DateSerial.TryToDateTime(45000.9999999999, DateSystem.Excel1900, out DateTime value));
        Assert.AreEqual(new DateTime(2023, 3, 16, 0, 0, 0), value);

        // The carry out of 1900-02-28 passes the missing day: 59.9999999999 becomes serial 60.
        Assert.IsTrue(DateSerial.TryGetParts(59.9999999999, DateSystem.Excel1900, out SerialDateParts bug));
        Assert.AreEqual(new SerialDateParts(1900, 2, 29, 0, 0, 0, 0), bug);
        Assert.IsTrue(DateSerial.TryGetParts(0.9999999999, DateSystem.Excel1900, out SerialDateParts one));
        Assert.AreEqual(new SerialDateParts(1900, 1, 1, 0, 0, 0, 0), one);
        Assert.IsTrue(DateSerial.TryGetParts(60.9999999999, DateSystem.Excel1900, out SerialDateParts sixtyOne));
        Assert.AreEqual(new SerialDateParts(1900, 3, 1, 0, 0, 0, 0), sixtyOne);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryGetParts_RoundingPastTheLastDay_StaysOnTheLastMillisecond()
    {
        double justBelow = Math.BitDecrement(2_958_466d);

        Assert.IsTrue(DateSerial.TryGetParts(justBelow, DateSystem.Excel1900, out SerialDateParts parts));
        Assert.AreEqual(new SerialDateParts(9999, 12, 31, 23, 59, 59, 999), parts);
        Assert.IsTrue(DateSerial.TryToDateTime(justBelow, DateSystem.Excel1900, out DateTime value));
        Assert.AreEqual(new DateTime(9999, 12, 31, 23, 59, 59, 999), value);
        Assert.IsTrue(DateSerial.TryToDateOnly(justBelow, DateSystem.Excel1900, out DateOnly date));
        Assert.AreEqual(new DateOnly(9999, 12, 31), date);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryToDateOnly_IgnoresTheTimeOfDay()
    {
        Assert.IsTrue(DateSerial.TryToDateOnly(45000.9999999999, DateSystem.Excel1900, out DateOnly date));
        Assert.AreEqual(new DateOnly(2023, 3, 15), date);
        Assert.IsTrue(DateSerial.TryToDateOnly(45000.5, DateSystem.Excel1904, out DateOnly date1904));
        Assert.AreEqual(new DateOnly(2027, 3, 16), date1904);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void FromTimeOnly_GivesTheFractionOfADay()
    {
        Assert.AreEqual(0d, DateSerial.FromTimeOnly(TimeOnly.MinValue));
        Assert.AreEqual(0.25, DateSerial.FromTimeOnly(new TimeOnly(6, 0)));
        Assert.AreEqual(0.5, DateSerial.FromTimeOnly(new TimeOnly(12, 0)));
        Assert.AreEqual(0.75, DateSerial.FromTimeOnly(new TimeOnly(18, 0)));
        Assert.AreEqual(1d / 24d, DateSerial.FromTimeOnly(new TimeOnly(1, 0)));
        Assert.AreEqual(1d / 86400d, DateSerial.FromTimeOnly(new TimeOnly(0, 0, 1)));
        Assert.AreEqual(86_399_999d / 86_400_000d, DateSerial.FromTimeOnly(new TimeOnly(23, 59, 59, 999)));
        Assert.IsLessThan(1d, DateSerial.FromTimeOnly(TimeOnly.MaxValue));
        Assert.IsGreaterThan(0.99999999999, DateSerial.FromTimeOnly(TimeOnly.MaxValue));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void FromDateTime_AddsTheTimeOfDayAsTheNearestBinary64()
    {
        Assert.AreEqual(45000.5, DateSerial.FromDateTime(new DateTime(2023, 3, 15, 12, 0, 0), DateSystem.Excel1900));
        Assert.AreEqual(45000.75, DateSerial.FromDateTime(new DateTime(2023, 3, 15, 18, 0, 0), DateSystem.Excel1900));
        Assert.AreEqual(43538.5, DateSerial.FromDateTime(new DateTime(2023, 3, 15, 12, 0, 0), DateSystem.Excel1904));
        Assert.AreEqual(1.5, DateSerial.FromDateTime(new DateTime(1900, 1, 1, 12, 0, 0), DateSystem.Excel1900));

        // 1/3 of a day has no exact binary form; the result is the nearest double of the exact rational.
        Assert.AreEqual(1d / 3d, DateSerial.FromTimeOnly(new TimeOnly(8, 0)));
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void FromDateTime_NearestBinary64_HoldsForRandomDatesAndTimes()
    {
        var random = new Random(20261211);
        for (int i = 0; i < 20000; i++)
        {
            long ticks = random.NextInt64(0, TicksPerDay);
            DateTime value = new DateTime(1900, 3, 1).AddDays(random.Next(0, 2_958_465 - 61)).AddTicks(ticks);
            int daySerial = (int)(DateOnly.FromDateTime(value).DayNumber - new DateOnly(1899, 12, 30).DayNumber);

            double serial = DateSerial.FromDateTime(value, DateSystem.Excel1900);

            Assert.IsTrue(IsNearest(serial, ((BigInteger)daySerial * TicksPerDay) + value.TimeOfDay.Ticks), value.ToString("O", CultureInfo.InvariantCulture));
        }

        for (int i = 0; i < 2000; i++)
        {
            long ticks = random.NextInt64(0, TicksPerDay);
            double serial = DateSerial.FromTimeOnly(new TimeOnly(ticks));
            Assert.IsTrue(IsNearest(serial, ticks), "ticks " + ticks.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void FromDateTime_LastTickOfTheLastDay_StaysBelowTheLimit()
    {
        double serial1900 = DateSerial.FromDateTime(DateTime.MaxValue, DateSystem.Excel1900);
        double serial1904 = DateSerial.FromDateTime(DateTime.MaxValue, DateSystem.Excel1904);

        Assert.IsLessThan(2_958_466d, serial1900);
        Assert.IsGreaterThan(2_958_465.99999, serial1900);
        Assert.IsLessThan(2_957_004d, serial1904);
        Assert.IsGreaterThan(2_957_003.99999, serial1904);
        Assert.IsTrue(DateSerial.TryToDateTime(serial1900, DateSystem.Excel1900, out DateTime back));
        Assert.AreEqual(new DateTime(9999, 12, 31, 23, 59, 59, 999), back);
    }

    // ---- .NET types, kinds and time zones ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void FromDateTime_IgnoresKindAndTimeZone()
    {
        var clock = new DateTime(2023, 3, 15, 13, 45, 30, 250);
        double unspecified = DateSerial.FromDateTime(DateTime.SpecifyKind(clock, DateTimeKind.Unspecified), DateSystem.Excel1900);
        double utc = DateSerial.FromDateTime(DateTime.SpecifyKind(clock, DateTimeKind.Utc), DateSystem.Excel1900);
        double local = DateSerial.FromDateTime(DateTime.SpecifyKind(clock, DateTimeKind.Local), DateSystem.Excel1900);

        Assert.AreEqual(unspecified, utc);
        Assert.AreEqual(unspecified, local);
        Assert.IsTrue(DateSerial.TryToDateTime(unspecified, DateSystem.Excel1900, out DateTime back));
        Assert.AreEqual(DateTimeKind.Unspecified, back.Kind);
        Assert.AreEqual(clock, back);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void Conversions_DoNotDependOnTheThreadCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            Assert.AreEqual(45000.5, DateSerial.FromDateTime(new DateTime(2023, 3, 15, 12, 0, 0), DateSystem.Excel1900));
            Assert.IsTrue(DateSerial.TryGetParts(45000.5, DateSystem.Excel1900, out SerialDateParts parts));
            Assert.AreEqual(new SerialDateParts(2023, 3, 15, 12, 0, 0, 0), parts);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void RoundTrip_RandomDatesFromAFixedSeed_ReturnTheSameMillisecond()
    {
        var random = new Random(1904);
        var origin1900 = new DateTime(1900, 1, 1);
        var origin1904 = new DateTime(1904, 1, 1);
        int days1900 = (new DateTime(9999, 12, 31) - origin1900).Days;
        int days1904 = (new DateTime(9999, 12, 31) - origin1904).Days;
        for (int i = 0; i < 30000; i++)
        {
            DateTime value1900 = origin1900.AddDays(random.Next(0, days1900 + 1)).AddMilliseconds(random.Next(0, 86_400_000));
            if (value1900.Year == 9999 && value1900.Month == 12 && value1900.Day == 31)
            {
                continue;
            }

            double serial = DateSerial.FromDateTime(value1900, DateSystem.Excel1900);
            Assert.IsTrue(DateSerial.TryToDateTime(serial, DateSystem.Excel1900, out DateTime back), value1900.ToString("O", CultureInfo.InvariantCulture));
            Assert.AreEqual(value1900, back);

            DateTime value1904 = origin1904.AddDays(random.Next(0, days1904 + 1)).AddMilliseconds(random.Next(0, 86_400_000));
            if (value1904.Year == 9999 && value1904.Month == 12 && value1904.Day == 31)
            {
                continue;
            }

            double serial1904 = DateSerial.FromDateTime(value1904, DateSystem.Excel1904);
            Assert.IsTrue(DateSerial.TryToDateTime(serial1904, DateSystem.Excel1904, out DateTime back1904), value1904.ToString("O", CultureInfo.InvariantCulture));
            Assert.AreEqual(value1904, back1904);
            Assert.AreEqual(serial1904 + 1462, DateSerial.FromDateTime(value1904, DateSystem.Excel1900), 1e-6);
        }
    }

    // ---- Weekdays (section 6.14.5) ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    [DataRow(0d, 7)]
    [DataRow(1d, 1)]
    [DataRow(2d, 2)]
    [DataRow(7d, 7)]
    [DataRow(8d, 1)]
    [DataRow(59d, 3)]
    [DataRow(60d, 4)]
    [DataRow(61d, 5)]
    [DataRow(62d, 6)]
    [DataRow(44927d, 1)]
    [DataRow(44927.9, 1)]
    public void TryGetWeekday_In1900System_ReproducesExcelIncludingBefore1900March1(double serial, int expected)
    {
        Assert.IsTrue(DateSerial.TryGetWeekday(serial, DateSystem.Excel1900, out int weekday));

        Assert.AreEqual(expected, weekday);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryGetWeekday_FromMarch1900_MatchesTheRealCalendar()
    {
        var date = new DateOnly(1900, 3, 1);
        for (int i = 0; i < 40000; i++)
        {
            double serial1900 = DateSerial.FromDateOnly(date, DateSystem.Excel1900);
            Assert.IsTrue(DateSerial.TryGetWeekday(serial1900, DateSystem.Excel1900, out int weekday));
            Assert.AreEqual((int)date.DayOfWeek + 1, weekday, date.ToString("O", CultureInfo.InvariantCulture));
            if (date >= new DateOnly(1904, 1, 1))
            {
                double serial1904 = DateSerial.FromDateOnly(date, DateSystem.Excel1904);
                Assert.IsTrue(DateSerial.TryGetWeekday(serial1904, DateSystem.Excel1904, out int weekday1904));
                Assert.AreEqual(weekday, weekday1904);
            }

            date = date.AddDays(1);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryGetWeekday_Before1900March_IsOneDayOffFromTheRealCalendar()
    {
        // Excel shows 1900-01-01 as a Sunday, but it was a Monday.
        Assert.IsTrue(DateSerial.TryGetWeekday(1, DateSystem.Excel1900, out int excel));
        Assert.AreEqual(1, excel);
        Assert.AreEqual(DayOfWeek.Monday, new DateOnly(1900, 1, 1).DayOfWeek);
        Assert.IsTrue(DateSerial.TryGetWeekday(59, DateSystem.Excel1900, out int february28));
        Assert.AreEqual((int)new DateOnly(1900, 2, 28).DayOfWeek, february28);
    }

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void TryGetWeekday_In1904System_AddsThe1462DaysFirst()
    {
        Assert.IsTrue(DateSerial.TryGetWeekday(0, DateSystem.Excel1904, out int friday));
        Assert.AreEqual(6, friday);
        Assert.AreEqual(DayOfWeek.Friday, new DateOnly(1904, 1, 1).DayOfWeek);
        Assert.IsTrue(DateSerial.TryGetWeekday(2_957_003, DateSystem.Excel1904, out int last));
        Assert.AreEqual((int)new DateOnly(9999, 12, 31).DayOfWeek + 1, last);
    }

    // ---- Parts type ----

    [TestMethod]
    [Requirement("FR-CHM-365")]
    public void SerialDateParts_IsAValueType()
    {
        var first = new SerialDateParts(2023, 3, 15, 12, 30, 45, 500);
        var same = new SerialDateParts(2023, 3, 15, 12, 30, 45, 500);

        Assert.AreEqual(first, same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(first, first with { Millisecond = 501 });
        (int year, int month, int day, int hour, int minute, int second, int millisecond) = first;
        Assert.AreEqual(2023 + 3 + 15 + 12 + 30 + 45 + 500, year + month + day + hour + minute + second + millisecond);
    }

    /// <summary>
    /// Tells whether <paramref name="value"/> is the binary64 nearest to <paramref name="ticks"/> / 864,000,000,000, with
    /// big-integer arithmetic that does not share the code under test.
    /// </summary>
    private static bool IsNearest(double value, BigInteger ticks)
    {
        BigInteger error = Distance(value, ticks);
        return error <= Distance(Math.BitIncrement(value), ticks) && error <= Distance(Math.BitDecrement(value), ticks);
    }

    // The distance |value - ticks / TicksPerDay| scaled by TicksPerDay * 2^120.
    private static BigInteger Distance(double value, BigInteger ticks)
    {
        long bits = BitConverter.DoubleToInt64Bits(value);
        int exponentBits = (int)((bits >> 52) & 0x7FF);
        long fraction = bits & 0xFFFFFFFFFFFFFL;
        BigInteger mantissa = exponentBits == 0 ? fraction : fraction | (1L << 52);
        int exponent = (exponentBits == 0 ? 1 : exponentBits) - 1075;
        BigInteger scaled = (mantissa * TicksPerDay) << (exponent + 120);
        return BigInteger.Abs(scaled - (ticks << 120));
    }
}
