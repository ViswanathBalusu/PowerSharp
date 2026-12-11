// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>Tests of <see cref="RepeatCount"/> (T20.04.01, FR-ANI-022, FR-ANI-804, chapter 20 sections 3.2 and 8.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-022")]
[Requirement("FR-ANI-804")]
public sealed class RepeatCountTests
{
    // ---- Construction and conversion ----

    [TestMethod]
    public void Default_IsZeroRepetitions()
    {
        RepeatCount value = default;

        Assert.IsFalse(value.IsIndefinite);
        Assert.AreEqual(0u, value.Thousandths);
        Assert.AreEqual(0.0, value.Count);
        Assert.AreEqual("0", value.ToString());
    }

    [TestMethod]
    public void One_IsOneThousandThousandths()
    {
        Assert.AreEqual(1000u, RepeatCount.One.Thousandths);
        Assert.AreEqual(1.0, RepeatCount.One.Count);
        Assert.AreEqual(RepeatCount.FromCount(1), RepeatCount.One);
    }

    [TestMethod]
    public void Indefinite_HasNoCount()
    {
        RepeatCount value = RepeatCount.Indefinite;

        Assert.IsTrue(value.IsIndefinite);
        Assert.IsNull(value.Count);
        Assert.IsNull(value.Thousandths);
        Assert.AreNotEqual(default, value);
    }

    [TestMethod]
    [DataRow(2500u, 2.5)]
    [DataRow(1000u, 1.0)]
    [DataRow(1u, 0.001)]
    [DataRow(500u, 0.5)]
    [DataRow(1_000_000_000u, 1_000_000.0)]
    public void FromThousandths_GivesTheCount(uint thousandths, double count)
    {
        var value = RepeatCount.FromThousandths(thousandths);

        Assert.AreEqual(thousandths, value.Thousandths);
        Assert.AreEqual(count, value.Count);
    }

    [TestMethod]
    [DataRow(2.5, 2500u)]
    [DataRow(3.0, 3000u)]
    [DataRow(0.0, 0u)]
    [DataRow(0.001, 1u)]
    [DataRow(0.0004, 0u)]
    [DataRow(0.0005, 1u)]
    [DataRow(1.0004, 1000u)]
    [DataRow(1.0005, 1001u)]
    [DataRow(1.2345, 1235u)]
    [DataRow(1_000_000.0, 1_000_000_000u)]
    public void FromCount_RoundsToTheNearestThousandth(double count, uint expected)
    {
        Assert.AreEqual(expected, RepeatCount.FromCount(count).Thousandths);
    }

    [TestMethod]
    public void WholeThousandths_ConvertToCountAndBackWithoutLoss()
    {
        // Every whole thousandth in the first two million, then a stride over the whole range up to the limit.
        for (uint thousandths = 0; thousandths <= 2_000_000; thousandths++)
        {
            var value = RepeatCount.FromThousandths(thousandths);
            Assert.AreEqual(thousandths, RepeatCount.FromCount(value.Count!.Value).Thousandths);
        }

        for (uint thousandths = 2_000_000; thousandths <= RepeatCount.MaxThousandths; thousandths += 99_991)
        {
            var value = RepeatCount.FromThousandths(thousandths);
            Assert.AreEqual(thousandths, RepeatCount.FromCount(value.Count!.Value).Thousandths, thousandths.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(RepeatCount.MaxThousandths, RepeatCount.FromCount(RepeatCount.FromThousandths(RepeatCount.MaxThousandths).Count!.Value).Thousandths);
        Assert.AreEqual(999_999_999u, RepeatCount.FromCount(RepeatCount.FromThousandths(999_999_999).Count!.Value).Thousandths);
    }

    [TestMethod]
    public void Limits_AreOneMillionRepetitions()
    {
        Assert.AreEqual(1_000_000_000u, RepeatCount.MaxThousandths);
        Assert.AreEqual(1_000_000.0, RepeatCount.MaxCount);
    }

    [TestMethod]
    public void FromThousandths_AboveTheLimit_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RepeatCount.FromThousandths(1_000_000_001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RepeatCount.FromThousandths(uint.MaxValue));
    }

    [TestMethod]
    [DataRow(-0.001)]
    [DataRow(-1.0)]
    [DataRow(1_000_000.001)]
    [DataRow(1_000_001.0)]
    [DataRow(double.MaxValue)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(double.NaN)]
    public void FromCount_OutOfRange_Throws(double count)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RepeatCount.FromCount(count));
    }

    [TestMethod]
    public void FromCount_NegativeZero_IsZero()
    {
        Assert.AreEqual(default, RepeatCount.FromCount(-0.0));
    }

    // ---- Parsing: the file holds thousandths ----

    [TestMethod]
    [DataRow("0", 0u, 0.0)]
    [DataRow("1000", 1000u, 1.0)]
    [DataRow("2500", 2500u, 2.5)]
    [DataRow("+2500", 2500u, 2.5)]
    [DataRow("002500", 2500u, 2.5)]
    [DataRow(" 2500\n", 2500u, 2.5)]
    [DataRow("1000000000", 1_000_000_000u, 1_000_000.0)]
    public void Parse_Thousandths(string text, uint thousandths, double count)
    {
        var value = RepeatCount.Parse(text, CultureInfo.InvariantCulture);

        Assert.AreEqual(thousandths, value.Thousandths);
        Assert.AreEqual(count, value.Count);
        Assert.IsTrue(RepeatCount.TryParse(text, CultureInfo.InvariantCulture, out RepeatCount tried));
        Assert.AreEqual(value, tried);
    }

    [TestMethod]
    public void Parse_Indefinite()
    {
        Assert.AreEqual(RepeatCount.Indefinite, RepeatCount.Parse("indefinite", CultureInfo.InvariantCulture));
        Assert.AreEqual(RepeatCount.Indefinite, RepeatCount.Parse(" indefinite ", CultureInfo.InvariantCulture));
        Assert.IsTrue(RepeatCount.TryParse("indefinite".AsSpan(), CultureInfo.InvariantCulture, out RepeatCount tried));
        Assert.IsTrue(tried.IsIndefinite);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("+")]
    [DataRow("-1")]
    [DataRow("2.5")]
    [DataRow("2,5")]
    [DataRow("1e3")]
    [DataRow("2500x")]
    [DataRow("Indefinite")]
    [DataRow("٢")]
    public void Parse_Malformed_Fails(string text)
    {
        Assert.ThrowsExactly<FormatException>(() => RepeatCount.Parse(text, CultureInfo.InvariantCulture));
        Assert.IsFalse(RepeatCount.TryParse(text, CultureInfo.InvariantCulture, out RepeatCount result));
        Assert.AreEqual(default, result);
    }

    [TestMethod]
    [DataRow("1000000001")]
    [DataRow("4294967295")]
    [DataRow("4294967296")]
    [DataRow("99999999999999999999999999")]
    public void Parse_AboveOneMillionRepetitions_Fails(string text)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => RepeatCount.Parse(text, CultureInfo.InvariantCulture));

        StringAssert.Contains(exception.Message, "limit");
        Assert.IsFalse(RepeatCount.TryParse(text, CultureInfo.InvariantCulture, out _));
        Assert.IsFalse(RepeatCount.TryParse(text.AsSpan(), CultureInfo.InvariantCulture, out _));
    }

    [TestMethod]
    public void Parse_Null_ThrowsOrFails()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => RepeatCount.Parse(null!, CultureInfo.InvariantCulture));
        Assert.ThrowsExactly<ArgumentNullException>(() => RepeatCount.Parse(null!, null));
        Assert.IsFalse(RepeatCount.TryParse((string?)null, CultureInfo.InvariantCulture, out _));
        Assert.IsFalse(RepeatCount.TryParse((string?)null, CultureInfo.InvariantCulture, out _));
        Assert.AreEqual(RepeatCount.FromThousandths(2500), RepeatCount.Parse("2500".AsSpan(), null));
    }

    // ---- Formatting ----

    [TestMethod]
    [DataRow(0u, "0")]
    [DataRow(1u, "1")]
    [DataRow(2500u, "2500")]
    [DataRow(1_000_000_000u, "1000000000")]
    public void ToString_IsTheThousandthsDigits(uint thousandths, string expected)
    {
        var value = RepeatCount.FromThousandths(thousandths);

        Assert.AreEqual(expected, value.ToString());
        Assert.AreEqual(expected, value.ToString("G", CultureInfo.InvariantCulture));
        Assert.AreEqual(expected, value.ToString(null, null));
    }

    [TestMethod]
    public void ToString_OfCount_WritesThousandthsNotTheCount()
    {
        Assert.AreEqual("2500", RepeatCount.FromCount(2.5).ToString());
        Assert.AreEqual("indefinite", RepeatCount.Indefinite.ToString());
    }

    [TestMethod]
    public void ToString_UnknownFormat_Throws()
    {
        Assert.ThrowsExactly<FormatException>(() => RepeatCount.One.ToString("F2", null));
    }

    [TestMethod]
    public void ToString_DoesNotDependOnTheCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.AreEqual("2500", RepeatCount.FromCount(2.5).ToString());
            Assert.AreEqual(2.5, RepeatCount.Parse("2500", CultureInfo.InvariantCulture).Count);
            Assert.AreEqual(RepeatCount.FromThousandths(2500), RepeatCount.FromCount(2.5));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void TryFormat_WritesAndRejectsSmallBuffers()
    {
        char[] chars = new char[16];
        Assert.IsTrue(RepeatCount.FromCount(2.5).TryFormat(chars, out int written, default, null));
        Assert.AreEqual("2500", new string(chars, 0, written));
        Assert.IsTrue(RepeatCount.Indefinite.TryFormat(chars, out written, "G", null));
        Assert.AreEqual("indefinite", new string(chars, 0, written));
        Assert.IsFalse(RepeatCount.Indefinite.TryFormat(chars.AsSpan(0, 9), out written, default, null));
        Assert.AreEqual(0, written);
        Assert.IsFalse(RepeatCount.FromThousandths(2500).TryFormat(chars.AsSpan(0, 3), out written, default, null));
        Assert.AreEqual(0, written);

        byte[] bytes = new byte[16];
        Assert.IsTrue(RepeatCount.FromCount(2.5).TryFormat(bytes, out written, default, null));
        Assert.AreEqual("2500", Encoding.ASCII.GetString(bytes, 0, written));
        Assert.IsTrue(RepeatCount.Indefinite.TryFormat(bytes, out written, default, null));
        Assert.AreEqual("indefinite", Encoding.ASCII.GetString(bytes, 0, written));
        Assert.IsFalse(RepeatCount.Indefinite.TryFormat(bytes.AsSpan(0, 9), out written, default, null));
        Assert.AreEqual(0, written);
        Assert.IsFalse(RepeatCount.FromThousandths(2500).TryFormat(bytes.AsSpan(0, 3), out written, default, null));
        Assert.AreEqual(0, written);

        Assert.ThrowsExactly<FormatException>(() => RepeatCount.One.TryFormat(new char[8], out _, "x", null));
        Assert.ThrowsExactly<FormatException>(() => RepeatCount.One.TryFormat(new byte[8], out _, "x", null));
    }

    [TestMethod]
    public void FormatThenParse_IsExact()
    {
        uint[] samples = [0, 1, 999, 1000, 1001, 2500, 65_535, 1_000_000, 123_456_789, 999_999_999, 1_000_000_000];
        foreach (uint thousandths in samples)
        {
            var value = RepeatCount.FromThousandths(thousandths);

            Assert.AreEqual(value, RepeatCount.Parse(value.ToString(), CultureInfo.InvariantCulture), thousandths.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(RepeatCount.Indefinite, RepeatCount.Parse(RepeatCount.Indefinite.ToString(), CultureInfo.InvariantCulture));
    }

    // ---- Equality ----

    [TestMethod]
    public void Equality_ComparesTheValue()
    {
        Assert.AreEqual(RepeatCount.FromCount(2.5), RepeatCount.Parse("2500", CultureInfo.InvariantCulture));
        Assert.AreEqual(RepeatCount.FromCount(2.5).GetHashCode(), RepeatCount.FromThousandths(2500).GetHashCode());
        Assert.IsTrue(RepeatCount.FromCount(2.5) == RepeatCount.FromThousandths(2500));
        Assert.IsTrue(RepeatCount.FromCount(2.5) != RepeatCount.FromThousandths(2501));
        Assert.AreEqual(RepeatCount.Indefinite, RepeatCount.Parse("indefinite", CultureInfo.InvariantCulture));
        Assert.AreNotEqual(RepeatCount.Indefinite, RepeatCount.FromThousandths(RepeatCount.MaxThousandths));
        Assert.AreNotEqual(RepeatCount.Indefinite, default);
        Assert.IsFalse(RepeatCount.One.Equals((object?)null));
        Assert.IsFalse(RepeatCount.One.Equals(1.0));
    }
}
