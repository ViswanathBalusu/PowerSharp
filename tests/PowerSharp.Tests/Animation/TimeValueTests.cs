// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>Tests of <see cref="TimeValue"/> (T20.04.01, FR-ANI-021, FR-ANI-804, chapter 20 sections 3.2 and 8.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-021")]
[Requirement("FR-ANI-804")]
public sealed class TimeValueTests
{
    // ---- Construction ----

    [TestMethod]
    public void Default_IsZeroMilliseconds()
    {
        TimeValue value = default;

        Assert.IsFalse(value.IsIndefinite);
        Assert.AreEqual(0u, value.Milliseconds);
        Assert.AreEqual(TimeSpan.Zero, value.Time);
        Assert.AreEqual(TimeValue.Zero, value);
        Assert.AreEqual("0", value.ToString());
    }

    [TestMethod]
    public void Indefinite_HasNoTime()
    {
        TimeValue value = TimeValue.Indefinite;

        Assert.IsTrue(value.IsIndefinite);
        Assert.IsNull(value.Time);
        Assert.IsNull(value.Milliseconds);
        Assert.AreNotEqual(TimeValue.Zero, value);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(1u)]
    [DataRow(500u)]
    [DataRow(60_000u)]
    [DataRow(uint.MaxValue)]
    public void FromMilliseconds_KeepsTheValue(uint milliseconds)
    {
        var value = TimeValue.FromMilliseconds(milliseconds);

        Assert.IsFalse(value.IsIndefinite);
        Assert.AreEqual(milliseconds, value.Milliseconds);
        Assert.AreEqual(TimeSpan.FromTicks(milliseconds * TimeSpan.TicksPerMillisecond), value.Time);
    }

    [TestMethod]
    public void MaxMilliseconds_Is4294967295()
    {
        Assert.AreEqual(4_294_967_295u, TimeValue.MaxMilliseconds);
    }

    [TestMethod]
    [DataRow(0L, 0u)]
    [DataRow(10_000L, 1u)]
    [DataRow(15_000_000L, 1500u)]
    [DataRow(4_999L, 0u)]
    [DataRow(5_000L, 1u)]
    [DataRow(14_999L, 1u)]
    [DataRow(15_000L, 2u)]
    public void FromTimeSpan_RoundsToTheNearestMillisecond(long ticks, uint expected)
    {
        Assert.AreEqual(expected, TimeValue.FromTimeSpan(TimeSpan.FromTicks(ticks)).Milliseconds);
    }

    [TestMethod]
    public void FromTimeSpan_AtTheLimit_IsAccepted()
    {
        var value = TimeValue.FromTimeSpan(TimeSpan.FromTicks(uint.MaxValue * TimeSpan.TicksPerMillisecond));

        Assert.AreEqual(uint.MaxValue, value.Milliseconds);
    }

    [TestMethod]
    public void FromTimeSpan_AboveTheLimit_Throws()
    {
        var tooLong = TimeSpan.FromTicks((uint.MaxValue + 1L) * TimeSpan.TicksPerMillisecond);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimeValue.FromTimeSpan(tooLong));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimeValue.FromTimeSpan(TimeSpan.MaxValue));
    }

    [TestMethod]
    public void FromTimeSpan_RoundsUpPastTheLimit_Throws()
    {
        // 4,294,967,295.5 ms rounds to 4,294,967,296.
        var tooLong = TimeSpan.FromTicks((uint.MaxValue * TimeSpan.TicksPerMillisecond) + 5_000);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimeValue.FromTimeSpan(tooLong));
    }

    [TestMethod]
    public void FromTimeSpan_Negative_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimeValue.FromTimeSpan(TimeSpan.FromTicks(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimeValue.FromTimeSpan(TimeSpan.MinValue));
    }

    // ---- Parsing ----

    [TestMethod]
    [DataRow("0", 0u)]
    [DataRow("1", 1u)]
    [DataRow("500", 500u)]
    [DataRow("0000500", 500u)]
    [DataRow("+500", 500u)]
    [DataRow("  500\t\r\n", 500u)]
    [DataRow("4294967295", 4_294_967_295u)]
    [DataRow("004294967295", 4_294_967_295u)]
    public void Parse_Milliseconds(string text, uint expected)
    {
        var value = TimeValue.Parse(text, CultureInfo.InvariantCulture);

        Assert.IsFalse(value.IsIndefinite);
        Assert.AreEqual(expected, value.Milliseconds);
        Assert.IsTrue(TimeValue.TryParse(text, CultureInfo.InvariantCulture, out TimeValue tried));
        Assert.AreEqual(value, tried);
    }

    [TestMethod]
    [DataRow("indefinite")]
    [DataRow(" indefinite ")]
    public void Parse_Indefinite(string text)
    {
        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Parse(text, CultureInfo.InvariantCulture));
        Assert.IsTrue(TimeValue.TryParse(text, CultureInfo.InvariantCulture, out TimeValue tried));
        Assert.IsTrue(tried.IsIndefinite);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("+")]
    [DataRow("-1")]
    [DataRow("-0")]
    [DataRow("1.5")]
    [DataRow("1,5")]
    [DataRow("1e3")]
    [DataRow("0x10")]
    [DataRow("1 000")]
    [DataRow("1500ms")]
    [DataRow("Indefinite")]
    [DataRow("INDEFINITE")]
    [DataRow("+indefinite")]
    [DataRow("indefinit")]
    [DataRow("١٢")]
    [DataRow("１")]
    public void Parse_Malformed_Fails(string text)
    {
        Assert.ThrowsExactly<FormatException>(() => TimeValue.Parse(text, CultureInfo.InvariantCulture));
        Assert.IsFalse(TimeValue.TryParse(text, CultureInfo.InvariantCulture, out TimeValue result));
        Assert.AreEqual(default, result);
    }

    [TestMethod]
    [DataRow("4294967296")]
    [DataRow("4294967296000")]
    [DataRow("99999999999999999999999999999")]
    [DataRow("00099999999999999999999999999999")]
    public void Parse_AboveTheLimit_Fails(string text)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => TimeValue.Parse(text, CultureInfo.InvariantCulture));

        StringAssert.Contains(exception.Message, "limit");
        Assert.IsFalse(TimeValue.TryParse(text, CultureInfo.InvariantCulture, out _));
    }

    [TestMethod]
    public void Parse_Null_ThrowsOrFails()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TimeValue.Parse(null!, CultureInfo.InvariantCulture));
        Assert.ThrowsExactly<ArgumentNullException>(() => TimeValue.Parse(null!, CultureInfo.InvariantCulture));
        Assert.IsFalse(TimeValue.TryParse((string?)null, CultureInfo.InvariantCulture, out TimeValue result));
        Assert.AreEqual(default, result);
        Assert.IsFalse(TimeValue.TryParse((string?)null, CultureInfo.InvariantCulture, out _));
    }

    [TestMethod]
    public void Parse_Span_MatchesString()
    {
        Assert.AreEqual(TimeValue.FromMilliseconds(250), TimeValue.Parse("250".AsSpan(), CultureInfo.InvariantCulture));
        Assert.IsTrue(TimeValue.TryParse("indefinite".AsSpan(), CultureInfo.InvariantCulture, out TimeValue indefinite));
        Assert.IsTrue(indefinite.IsIndefinite);
        Assert.IsFalse(TimeValue.TryParse("x".AsSpan(), CultureInfo.InvariantCulture, out _));
        Assert.AreEqual(TimeValue.FromMilliseconds(7), TimeValue.Parse("7", CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void Parse_LongMalformedText_TruncatesTheMessage()
    {
        string text = new('x', 500);

        FormatException exception = Assert.ThrowsExactly<FormatException>(() => TimeValue.Parse(text, CultureInfo.InvariantCulture));

        Assert.IsLessThan(200, exception.Message.Length);
    }

    // ---- Formatting ----

    [TestMethod]
    [DataRow(0u, "0")]
    [DataRow(7u, "7")]
    [DataRow(1500u, "1500")]
    [DataRow(1_000_000u, "1000000")]
    [DataRow(uint.MaxValue, "4294967295")]
    public void ToString_IsTheMillisecondDigits(uint milliseconds, string expected)
    {
        var value = TimeValue.FromMilliseconds(milliseconds);

        Assert.AreEqual(expected, value.ToString());
        Assert.AreEqual(expected, value.ToString(null, null));
        Assert.AreEqual(expected, value.ToString("G", CultureInfo.InvariantCulture));
        Assert.AreEqual(expected, value.ToString(string.Empty, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void ToString_Indefinite_IsTheToken()
    {
        Assert.AreEqual("indefinite", TimeValue.Indefinite.ToString());
    }

    [TestMethod]
    public void ToString_UnknownFormat_Throws()
    {
        Assert.ThrowsExactly<FormatException>(() => TimeValue.FromMilliseconds(1).ToString("D", null));
        Assert.ThrowsExactly<FormatException>(() => TimeValue.FromMilliseconds(1).ToString("g", null));
    }

    [TestMethod]
    public void ToString_DoesNotDependOnTheCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.AreEqual("1234567", TimeValue.FromMilliseconds(1_234_567).ToString());
            Assert.AreEqual("1234567", TimeValue.FromMilliseconds(1_234_567).ToString(null, CultureInfo.CurrentCulture));
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.AreEqual(TimeValue.FromMilliseconds(1_234_567), TimeValue.Parse("1234567", CultureInfo.InvariantCulture));
            Assert.IsFalse(TimeValue.TryParse("1.234.567", CultureInfo.InvariantCulture, out _));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void TryFormat_Chars_WritesTheText()
    {
        Span<char> buffer = stackalloc char[16];

        Assert.IsTrue(TimeValue.FromMilliseconds(1500).TryFormat(buffer, out int written, default, null));
        Assert.AreEqual("1500", buffer.Slice(0, written).ToString());
        Assert.IsTrue(TimeValue.Indefinite.TryFormat(buffer, out written, "G", null));
        Assert.AreEqual("indefinite", buffer.Slice(0, written).ToString());
    }

    [TestMethod]
    public void TryFormat_Chars_TooSmall_ReturnsFalse()
    {
        char[] small = new char[3];

        Assert.IsFalse(TimeValue.FromMilliseconds(1500).TryFormat(small, out int written, default, null));
        Assert.AreEqual(0, written);
        Assert.IsFalse(TimeValue.Indefinite.TryFormat(small, out written, default, null));
        Assert.AreEqual(0, written);
        Assert.ThrowsExactly<FormatException>(() => TimeValue.Zero.TryFormat(new char[4], out _, "x", null));
    }

    [TestMethod]
    public void TryFormat_Utf8_WritesTheText()
    {
        byte[] buffer = new byte[16];

        Assert.IsTrue(TimeValue.FromMilliseconds(4_294_967_295).TryFormat(buffer, out int written, default, null));
        Assert.AreEqual("4294967295", Encoding.ASCII.GetString(buffer, 0, written));
        Assert.IsTrue(TimeValue.Indefinite.TryFormat(buffer, out written, "G", null));
        Assert.AreEqual("indefinite", Encoding.ASCII.GetString(buffer, 0, written));

        byte[] small = new byte[4];
        Assert.IsFalse(TimeValue.Indefinite.TryFormat(small, out written, default, null));
        Assert.AreEqual(0, written);
        Assert.IsFalse(TimeValue.FromMilliseconds(12345).TryFormat(small, out written, default, null));
        Assert.AreEqual(0, written);
        Assert.ThrowsExactly<FormatException>(() => TimeValue.Zero.TryFormat(new byte[4], out _, "x", null));
    }

    [TestMethod]
    public void FormatThenParse_IsExact()
    {
        uint[] samples = [0, 1, 9, 10, 99, 100, 999, 1000, 1500, 65_535, 65_536, 1_000_000, 2_147_483_647, 2_147_483_648, 4_294_967_294, 4_294_967_295];
        foreach (uint milliseconds in samples)
        {
            var value = TimeValue.FromMilliseconds(milliseconds);

            Assert.AreEqual(value, TimeValue.Parse(value.ToString(), CultureInfo.InvariantCulture), milliseconds.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(value, TimeValue.Parse(string.Format(CultureInfo.InvariantCulture, "{0}", value), CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Parse(TimeValue.Indefinite.ToString(), CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void ParseThenFormat_NormalizesTheText()
    {
        Assert.AreEqual("500", TimeValue.Parse("+0500", CultureInfo.InvariantCulture).ToString());
        Assert.AreEqual("0", TimeValue.Parse("000", CultureInfo.InvariantCulture).ToString());
        Assert.AreEqual("indefinite", TimeValue.Parse(" indefinite\n", CultureInfo.InvariantCulture).ToString());
    }

    // ---- Equality ----

    [TestMethod]
    public void Equality_ComparesTheValue()
    {
        Assert.AreEqual(TimeValue.FromMilliseconds(500), TimeValue.Parse("500", CultureInfo.InvariantCulture));
        Assert.AreEqual(TimeValue.FromMilliseconds(500).GetHashCode(), TimeValue.Parse("0500", CultureInfo.InvariantCulture).GetHashCode());
        Assert.IsTrue(TimeValue.FromMilliseconds(500) == TimeValue.FromTimeSpan(TimeSpan.FromMilliseconds(500)));
        Assert.IsTrue(TimeValue.FromMilliseconds(500) != TimeValue.FromMilliseconds(501));
        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Parse("indefinite", CultureInfo.InvariantCulture));
        Assert.AreEqual(TimeValue.Indefinite.GetHashCode(), TimeValue.Parse("indefinite", CultureInfo.InvariantCulture).GetHashCode());
        Assert.AreNotEqual(TimeValue.Indefinite, TimeValue.FromMilliseconds(uint.MaxValue));
        Assert.AreNotEqual(TimeValue.Indefinite, TimeValue.Zero);
        Assert.IsTrue(TimeValue.Zero.Equals((object)default(TimeValue)));
        Assert.IsFalse(TimeValue.Zero.Equals((object?)null));
        Assert.IsFalse(TimeValue.Zero.Equals(TimeSpan.Zero));
    }

    [TestMethod]
    public void NullableValue_DistinguishesAbsentFromIndefiniteAndZero()
    {
        TimeValue? absent = null;
        TimeValue? zero = TimeValue.Zero;
        TimeValue? indefinite = TimeValue.Indefinite;

        Assert.AreNotEqual(absent, zero);
        Assert.AreNotEqual(absent, indefinite);
        Assert.AreNotEqual(zero, indefinite);
    }

    // ---- Saturating computations (FR-ANI-804) ----

    [TestMethod]
    public void Add_Finite_Sums()
    {
        Assert.AreEqual(TimeValue.FromMilliseconds(1750), TimeValue.FromMilliseconds(1500) + TimeValue.FromMilliseconds(250));
        Assert.AreEqual(TimeValue.FromMilliseconds(250), TimeValue.Add(TimeValue.Zero, TimeValue.FromMilliseconds(250)));
    }

    [TestMethod]
    public void Add_PastTheLimit_Saturates()
    {
        var max = TimeValue.FromMilliseconds(uint.MaxValue);

        Assert.AreEqual(max, max + TimeValue.FromMilliseconds(1));
        Assert.AreEqual(max, max + max);
        Assert.AreEqual(max, TimeValue.FromMilliseconds(3_000_000_000) + TimeValue.FromMilliseconds(3_000_000_000));
        Assert.AreEqual(max, max + TimeValue.Zero);
    }

    [TestMethod]
    public void Add_Indefinite_IsIndefinite()
    {
        var one = TimeValue.FromMilliseconds(1);

        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Indefinite + one);
        Assert.AreEqual(TimeValue.Indefinite, one + TimeValue.Indefinite);
        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Indefinite + TimeValue.Indefinite);
    }

    [TestMethod]
    public void Multiply_ByRepeatCount_ScalesAndRounds()
    {
        var duration = TimeValue.FromMilliseconds(500);

        Assert.AreEqual(TimeValue.FromMilliseconds(500), duration.Multiply(RepeatCount.One));
        Assert.AreEqual(TimeValue.FromMilliseconds(1250), duration.Multiply(RepeatCount.FromThousandths(2500)));
        Assert.AreEqual(TimeValue.Zero, duration.Multiply(RepeatCount.FromThousandths(0)));
        Assert.AreEqual(TimeValue.Zero, default(TimeValue).Multiply(RepeatCount.FromThousandths(1_000_000_000)));

        // 3 ms x 1.5 = 4.5 -> 5; 3 ms x 1.499 = 4.497 -> 4; 1 ms x 0.5 = 0.5 -> 1; 1 ms x 0.499 -> 0.
        Assert.AreEqual(TimeValue.FromMilliseconds(5), TimeValue.FromMilliseconds(3).Multiply(RepeatCount.FromThousandths(1500)));
        Assert.AreEqual(TimeValue.FromMilliseconds(4), TimeValue.FromMilliseconds(3).Multiply(RepeatCount.FromThousandths(1499)));
        Assert.AreEqual(TimeValue.FromMilliseconds(1), TimeValue.FromMilliseconds(1).Multiply(RepeatCount.FromThousandths(500)));
        Assert.AreEqual(TimeValue.Zero, TimeValue.FromMilliseconds(1).Multiply(RepeatCount.FromThousandths(499)));
    }

    [TestMethod]
    public void Multiply_PastTheLimit_Saturates()
    {
        var max = TimeValue.FromMilliseconds(uint.MaxValue);

        Assert.AreEqual(max, max.Multiply(RepeatCount.FromThousandths(1_000_000_000)));
        Assert.AreEqual(max, max.Multiply(RepeatCount.FromThousandths(1001)));
        Assert.AreEqual(max, TimeValue.FromMilliseconds(1_000_000_000).Multiply(RepeatCount.FromCount(5)));
        Assert.AreEqual(max, TimeValue.FromMilliseconds(5_000).Multiply(RepeatCount.FromCount(1_000_000)));
        Assert.AreEqual(TimeValue.FromMilliseconds(4_000_000_000), TimeValue.FromMilliseconds(2_000_000_000).Multiply(RepeatCount.FromCount(2)));
    }

    [TestMethod]
    public void Multiply_Indefinite_IsIndefinite()
    {
        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Indefinite.Multiply(RepeatCount.One));
        Assert.AreEqual(TimeValue.Indefinite, TimeValue.FromMilliseconds(500).Multiply(RepeatCount.Indefinite));
        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Zero.Multiply(RepeatCount.Indefinite));
        Assert.AreEqual(TimeValue.Indefinite, TimeValue.Indefinite.Multiply(RepeatCount.Indefinite));
    }
}
