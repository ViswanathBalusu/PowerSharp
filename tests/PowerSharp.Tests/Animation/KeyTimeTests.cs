// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>Tests of <see cref="KeyTime"/> (T20.04.01, chapter 20 section 3.2, SR-ANI-063, FR-ANI-063, FR-ANI-804).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-063")]
[Requirement("FR-ANI-804")]
public sealed class KeyTimeTests
{
    // ---- Construction ----

    [TestMethod]
    public void Default_IsTheStart()
    {
        KeyTime value = default;

        Assert.IsFalse(value.IsIndefinite);
        Assert.AreEqual(new Ratio(0), value.Fraction);
        Assert.AreEqual(KeyTime.Start, value);
        Assert.AreEqual("0", value.ToString());
    }

    [TestMethod]
    public void End_IsTheWholeDuration()
    {
        Assert.AreEqual(100_000, KeyTime.MaxUnits);
        Assert.AreEqual(Ratio.One, KeyTime.End.Fraction);
        Assert.AreEqual("100000", KeyTime.End.ToString());
    }

    [TestMethod]
    public void Indefinite_HasNoFraction()
    {
        Assert.IsTrue(KeyTime.Indefinite.IsIndefinite);
        Assert.IsNull(KeyTime.Indefinite.Fraction);
        Assert.AreNotEqual(KeyTime.Start, KeyTime.Indefinite);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(50_000)]
    [DataRow(100_000)]
    public void FromRatio_KeepsTheUnits(int units)
    {
        var value = KeyTime.FromRatio(new Ratio(units));

        Assert.AreEqual(new Ratio(units), value.Fraction);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(100_001)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void FromRatio_OutOfRange_Throws(int units)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyTime.FromRatio(new Ratio(units)));
    }

    [TestMethod]
    [DataRow(0.0, 0)]
    [DataRow(0.5, 50_000)]
    [DataRow(1.0, 100_000)]
    [DataRow(0.123456, 12_346)]
    [DataRow(0.000004, 0)]
    [DataRow(0.000005, 1)]
    public void FromFraction_RoundsToTheNearestUnit(double fraction, int expectedUnits)
    {
        Assert.AreEqual(new Ratio(expectedUnits), KeyTime.FromFraction(fraction).Fraction);
    }

    [TestMethod]
    [DataRow(-0.00001)]
    [DataRow(1.00001)]
    [DataRow(2.0)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void FromFraction_OutOfRange_Throws(double fraction)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyTime.FromFraction(fraction));
    }

    // ---- Parsing ----

    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("1", 1)]
    [DataRow("25000", 25_000)]
    [DataRow("+25000", 25_000)]
    [DataRow("0025000", 25_000)]
    [DataRow(" 100000 ", 100_000)]
    public void Parse_Units(string text, int units)
    {
        var value = KeyTime.Parse(text, CultureInfo.InvariantCulture);

        Assert.AreEqual(new Ratio(units), value.Fraction);
        Assert.IsTrue(KeyTime.TryParse(text, CultureInfo.InvariantCulture, out KeyTime tried));
        Assert.AreEqual(value, tried);
    }

    [TestMethod]
    public void Parse_Indefinite()
    {
        Assert.AreEqual(KeyTime.Indefinite, KeyTime.Parse("indefinite", CultureInfo.InvariantCulture));
        Assert.AreEqual(KeyTime.Indefinite, KeyTime.Parse("\tindefinite\n", CultureInfo.InvariantCulture));
        Assert.IsTrue(KeyTime.TryParse("indefinite".AsSpan(), CultureInfo.InvariantCulture, out KeyTime tried));
        Assert.IsTrue(tried.IsIndefinite);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("-1")]
    [DataRow("0.5")]
    [DataRow("50%")]
    [DataRow("1e5")]
    [DataRow("Indefinite")]
    [DataRow("٥")]
    public void Parse_Malformed_Fails(string text)
    {
        Assert.ThrowsExactly<FormatException>(() => KeyTime.Parse(text, CultureInfo.InvariantCulture));
        Assert.IsFalse(KeyTime.TryParse(text, CultureInfo.InvariantCulture, out KeyTime result));
        Assert.AreEqual(default, result);
    }

    [TestMethod]
    [DataRow("100001")]
    [DataRow("4294967295")]
    [DataRow("99999999999999999999999999")]
    public void Parse_AboveTheLimit_Fails(string text)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => KeyTime.Parse(text, CultureInfo.InvariantCulture));

        StringAssert.Contains(exception.Message, "limit");
        Assert.IsFalse(KeyTime.TryParse(text, CultureInfo.InvariantCulture, out _));
        Assert.IsFalse(KeyTime.TryParse(text.AsSpan(), CultureInfo.InvariantCulture, out _));
    }

    [TestMethod]
    public void Parse_Null_ThrowsOrFails()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => KeyTime.Parse(null!, CultureInfo.InvariantCulture));
        Assert.ThrowsExactly<ArgumentNullException>(() => KeyTime.Parse(null!, null));
        Assert.IsFalse(KeyTime.TryParse((string?)null, CultureInfo.InvariantCulture, out _));
        Assert.IsFalse(KeyTime.TryParse((string?)null, CultureInfo.InvariantCulture, out _));
        Assert.AreEqual(KeyTime.FromRatio(new Ratio(300)), KeyTime.Parse("300".AsSpan(), null));
    }

    // ---- Formatting ----

    [TestMethod]
    [DataRow(0, "0")]
    [DataRow(1, "1")]
    [DataRow(50_000, "50000")]
    [DataRow(100_000, "100000")]
    public void ToString_IsTheUnitDigits(int units, string expected)
    {
        var value = KeyTime.FromRatio(new Ratio(units));

        Assert.AreEqual(expected, value.ToString());
        Assert.AreEqual(expected, value.ToString("G", CultureInfo.InvariantCulture));
        Assert.AreEqual(expected, value.ToString(null, null));
        Assert.AreEqual("indefinite", KeyTime.Indefinite.ToString());
    }

    [TestMethod]
    public void ToString_UnknownFormat_Throws()
    {
        Assert.ThrowsExactly<FormatException>(() => KeyTime.End.ToString("P", null));
    }

    [TestMethod]
    public void TryFormat_WritesAndRejectsSmallBuffers()
    {
        char[] chars = new char[16];
        Assert.IsTrue(KeyTime.FromFraction(0.25).TryFormat(chars, out int written, default, null));
        Assert.AreEqual("25000", new string(chars, 0, written));
        Assert.IsTrue(KeyTime.Indefinite.TryFormat(chars, out written, "G", null));
        Assert.AreEqual("indefinite", new string(chars, 0, written));
        Assert.IsFalse(KeyTime.End.TryFormat(chars.AsSpan(0, 5), out written, default, null));
        Assert.AreEqual(0, written);
        Assert.IsFalse(KeyTime.Indefinite.TryFormat(chars.AsSpan(0, 9), out written, default, null));
        Assert.AreEqual(0, written);

        byte[] bytes = new byte[16];
        Assert.IsTrue(KeyTime.FromFraction(0.25).TryFormat(bytes, out written, default, null));
        Assert.AreEqual("25000", Encoding.ASCII.GetString(bytes, 0, written));
        Assert.IsTrue(KeyTime.Indefinite.TryFormat(bytes, out written, default, null));
        Assert.AreEqual("indefinite", Encoding.ASCII.GetString(bytes, 0, written));
        Assert.IsFalse(KeyTime.End.TryFormat(bytes.AsSpan(0, 5), out written, default, null));
        Assert.AreEqual(0, written);
        Assert.IsFalse(KeyTime.Indefinite.TryFormat(bytes.AsSpan(0, 9), out written, default, null));
        Assert.AreEqual(0, written);

        Assert.ThrowsExactly<FormatException>(() => KeyTime.End.TryFormat(new char[8], out _, "x", null));
        Assert.ThrowsExactly<FormatException>(() => KeyTime.End.TryFormat(new byte[8], out _, "x", null));
    }

    [TestMethod]
    public void FormatThenParse_IsExactForEveryUnit()
    {
        for (int units = 0; units <= KeyTime.MaxUnits; units++)
        {
            var value = KeyTime.FromRatio(new Ratio(units));

            Assert.AreEqual(value, KeyTime.Parse(value.ToString(), CultureInfo.InvariantCulture), units.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(KeyTime.Indefinite, KeyTime.Parse(KeyTime.Indefinite.ToString(), CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void ToString_DoesNotDependOnTheCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.AreEqual("50000", KeyTime.FromFraction(0.5).ToString());
            Assert.AreEqual(KeyTime.FromFraction(0.5), KeyTime.Parse("50000", CultureInfo.InvariantCulture));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- Equality ----

    [TestMethod]
    public void Equality_ComparesTheValue()
    {
        Assert.AreEqual(KeyTime.FromFraction(0.5), KeyTime.Parse("50000", CultureInfo.InvariantCulture));
        Assert.AreEqual(KeyTime.FromFraction(0.5).GetHashCode(), KeyTime.Parse("050000", CultureInfo.InvariantCulture).GetHashCode());
        Assert.IsTrue(KeyTime.FromFraction(0.5) == KeyTime.FromRatio(Ratio.FromPercent(50)));
        Assert.IsTrue(KeyTime.FromFraction(0.5) != KeyTime.FromFraction(0.6));
        Assert.AreEqual(KeyTime.Indefinite, KeyTime.Parse("indefinite", CultureInfo.InvariantCulture));
        Assert.AreNotEqual(KeyTime.Indefinite, KeyTime.End);
        Assert.IsFalse(KeyTime.End.Equals((object?)null));
        Assert.IsFalse(KeyTime.End.Equals(Ratio.One));
    }
}
