// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

// T04.01.07: the text forms of Length, Angle and Ratio (FR-CORE-007, FR-CORE-008, FR-CORE-045, FR-CORE-063).
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class UnitFormattingTests
{
    private static readonly long[] s_sampleLengths =
    [
        0, 1, -1, 2, 127, 635, 4_762, 4_763, 9_525, 12_700, 156_790, 158_750, 360_000, 457_200, 914_400, -914_400,
        1_234_567_890, -1_234_567_890, 27_273_042_316_900, -27_273_042_329_600,
        long.MaxValue, long.MinValue, long.MaxValue - 1, long.MinValue + 1,
    ];

    private static readonly int[] s_sampleUnits =
    [
        0, 1, -1, 2, 3, -3, 29_999, 30_000, -30_000, 30_001, 2_730_000, 5_400_000, 21_600_000, -5_400_000, 12_345_678,
        int.MaxValue, int.MinValue, int.MaxValue - 1, int.MinValue + 1,
    ];

    // ---- Length: forms of FR-CORE-007 ----

    [TestMethod]
    [Requirement("FR-CORE-007")]
    [DataRow(914_400L, "914400 EMU")]
    [DataRow(0L, "0 EMU")]
    [DataRow(-5L, "-5 EMU")]
    [DataRow(long.MaxValue, "9223372036854775807 EMU")]
    [DataRow(long.MinValue, "-9223372036854775808 EMU")]
    public void Length_ToString_IsTheInvariantEmuForm(long emu, string expected)
    {
        var length = new Length(emu);

        Assert.AreEqual(expected, length.ToString());
        Assert.AreEqual(expected, length.ToString(null, null));
        Assert.AreEqual(expected, length.ToString(string.Empty, CultureInfo.InvariantCulture));
        Assert.AreEqual(expected, length.ToString("G", null));
    }

    [TestMethod]
    [Requirement("FR-CORE-007")]
    [DataRow(914_400L, "914400")]
    [DataRow(0L, "0")]
    [DataRow(-1L, "-1")]
    [DataRow(long.MinValue, "-9223372036854775808")]
    public void Length_FormatE_IsTheEmuInteger(long emu, string expected)
    {
        Assert.AreEqual(expected, new Length(emu).ToString("E", null));
    }

    [TestMethod]
    [Requirement("FR-CORE-007")]
    [DataRow(914_400L, "pt", "72pt")]
    [DataRow(158_750L, "pt", "12.5pt")]
    [DataRow(0L, "pt", "0pt")]
    [DataRow(-158_750L, "pt", "-12.5pt")]
    [DataRow(156_790L, "pt", "12.345669pt")]
    [DataRow(156_790L, "pt0", "12pt")]
    [DataRow(156_790L, "pt1", "12.3pt")]
    [DataRow(156_790L, "pt2", "12.35pt")]
    [DataRow(156_790L, "pt3", "12.346pt")]
    [DataRow(12_700L, "pt2", "1pt")]
    [DataRow(914_400L, "in", "1in")]
    [DataRow(457_200L, "in", "0.5in")]
    [DataRow(1L, "in", "0.000001in")]
    [DataRow(1L, "in2", "0in")]
    [DataRow(-1L, "in2", "0in")]
    [DataRow(-1L, "in", "-0.000001in")]
    [DataRow(360_000L, "cm", "1cm")]
    [DataRow(180_000L, "cm", "0.5cm")]
    [DataRow(1_000_000L, "cm", "2.777778cm")]
    [DataRow(1_000_000L, "cm1", "2.8cm")]
    [DataRow(36_000L, "mm", "1mm")]
    [DataRow(18_000L, "mm", "0.5mm")]
    [DataRow(18_000L, "mm0", "1mm")]
    [DataRow(-18_000L, "mm0", "-1mm")]
    [DataRow(54_000L, "mm0", "2mm")]
    [DataRow(152_400L, "pc", "1pc")]
    [DataRow(76_200L, "pc", "0.5pc")]
    [DataRow(9_525L, "px", "1px")]
    [DataRow(4_762L, "px", "0.499948px")]
    [DataRow(4_762L, "px2", "0.5px")]
    [DataRow(914_400L, "px", "96px")]
    public void Length_UnitFormats_WriteTheValueWithTheLowercaseUnit(long emu, string format, string expected)
    {
        var length = new Length(emu);

        Assert.AreEqual(expected, length.ToString(format, null));
        Assert.AreEqual(expected, string.Format(CultureInfo.InvariantCulture, "{0:" + format + "}", length));
    }

    [TestMethod]
    [Requirement("FR-CORE-007")]
    public void Length_UnitFormats_RoundTiesAwayFromZeroAndTrimTrailingZeros()
    {
        // 6,350 EMU is exactly half a point; 19,050 EMU is exactly 1.5 points.
        Assert.AreEqual("1pt", new Length(6_350).ToString("pt0", null));
        Assert.AreEqual("-1pt", new Length(-6_350).ToString("pt0", null));
        Assert.AreEqual("2pt", new Length(19_050).ToString("pt0", null));
        Assert.AreEqual("-2pt", new Length(-19_050).ToString("pt0", null));
        Assert.AreEqual("0.5pt", new Length(6_350).ToString("pt", null));
        Assert.AreEqual("1.5pt", new Length(19_050).ToString("pt9", null));
        Assert.AreEqual("100pt", Length.FromPoints(100).ToString("pt9", null));
        Assert.AreEqual("10.01pt", Length.FromPoints(10.01).ToString("pt", null));
    }

    [TestMethod]
    [Requirement("FR-CORE-007")]
    public void Length_UnitFormats_MatchADecimalReference()
    {
        (string Token, long Divisor)[] units =
        [
            ("pt", Length.EmuPerPoint),
            ("in", Length.EmuPerInch),
            ("cm", Length.EmuPerCentimeter),
            ("mm", Length.EmuPerMillimeter),
            ("pc", Length.EmuPerPica),
            ("px", Length.EmuPerPixelAt96Dpi),
        ];

        foreach (long emu in s_sampleLengths)
        {
            var length = new Length(emu);
            foreach ((string token, long divisor) in units)
            {
                Assert.AreEqual(Reference(emu, divisor, 6, token), length.ToString(token, null), $"{emu} EMU, {token}");
                for (int decimals = 0; decimals <= 9; decimals++)
                {
                    string format = token + decimals.ToString(CultureInfo.InvariantCulture);
                    Assert.AreEqual(Reference(emu, divisor, decimals, token), length.ToString(format, null), $"{emu} EMU, {format}");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-007")]
    public void Length_DefaultUnitDecimals_IdentifyEveryEmu()
    {
        // Six decimals are enough for the parser (T04.01.08) to return the same EMU in every unit.
        long[] emus = [1, 2, 3, 7, 127, 635, 4_762, 99_999, 1_234_567, 914_399, 914_401];
        string[] formats = ["pt", "in", "cm", "mm", "pc", "px"];
        long[] divisors = [Length.EmuPerPoint, Length.EmuPerInch, Length.EmuPerCentimeter, Length.EmuPerMillimeter, Length.EmuPerPica, Length.EmuPerPixelAt96Dpi];

        foreach (long emu in emus)
        {
            for (int i = 0; i < formats.Length; i++)
            {
                string text = new Length(emu).ToString(formats[i], null);
                decimal value = decimal.Parse(text[..^2], NumberStyles.Float, CultureInfo.InvariantCulture);
                long back = (long)Math.Round(value * divisors[i], MidpointRounding.AwayFromZero);

                Assert.AreEqual(emu, back, $"{emu} EMU as {text}");
            }
        }
    }

    // ---- Angle: FR-CORE-045 ----

    [TestMethod]
    [Requirement("FR-CORE-045")]
    [DataRow(2_730_000, "45.5deg")]
    [DataRow(0, "0deg")]
    [DataRow(5_400_000, "90deg")]
    [DataRow(21_600_000, "360deg")]
    [DataRow(-5_400_000, "-90deg")]
    [DataRow(1, "0.00002deg")]
    [DataRow(-1, "-0.00002deg")]
    [DataRow(3, "0.00005deg")]
    [DataRow(60_000, "1deg")]
    [DataRow(61_500, "1.025deg")]
    [DataRow(1_500, "0.025deg")]
    [DataRow(2_730_001, "45.50002deg")]
    [DataRow(int.MaxValue, "35791.39412deg")]
    [DataRow(int.MinValue, "-35791.39413deg")]
    public void Angle_ToString_IsDegreesWithUpToFiveDecimals(int units, string expected)
    {
        var angle = new Angle(units);

        Assert.AreEqual(expected, angle.ToString());
        Assert.AreEqual(expected, angle.ToString(null, null));
        Assert.AreEqual(expected, angle.ToString("G", CultureInfo.InvariantCulture));
        Assert.AreEqual(expected, angle.ToString("deg5", null));
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    [DataRow(2_730_000, "deg0", "46deg")]
    [DataRow(2_729_999, "deg0", "45deg")]
    [DataRow(2_730_000, "deg1", "45.5deg")]
    [DataRow(2_733_000, "deg1", "45.6deg")]
    [DataRow(2_733_000, "deg2", "45.55deg")]
    [DataRow(-2_733_000, "deg1", "-45.6deg")]
    [DataRow(30_000, "deg0", "1deg")]
    [DataRow(-30_000, "deg0", "-1deg")]
    [DataRow(29_999, "deg0", "0deg")]
    [DataRow(-29_999, "deg0", "0deg")]
    [DataRow(1, "deg9", "0.000016667deg")]
    [DataRow(1, "deg6", "0.000017deg")]
    [DataRow(5_400_000, "deg9", "90deg")]
    public void Angle_DecimalSuffix_SetsTheMaximumDecimals(int units, string format, string expected)
    {
        Assert.AreEqual(expected, new Angle(units).ToString(format, null));
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    public void Angle_Formats_MatchADecimalReference()
    {
        foreach (int units in s_sampleUnits)
        {
            var angle = new Angle(units);
            Assert.AreEqual(Reference(units, 60_000, 5, "deg"), angle.ToString(), $"{units} units");
            for (int decimals = 0; decimals <= 9; decimals++)
            {
                string format = "deg" + decimals.ToString(CultureInfo.InvariantCulture);
                Assert.AreEqual(Reference(units, 60_000, decimals, "deg"), angle.ToString(format, null), $"{units} units, {format}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    public void Angle_ToString_KeepsAnUnnormalizedValue()
    {
        Assert.AreEqual("360deg", new Angle(Angle.FullCircleUnits).ToString());
        Assert.AreEqual("-90deg", new Angle(-5_400_000).ToString());
        Assert.AreEqual("0deg", Angle.Zero.ToString());
        Assert.AreEqual("90deg", Angle.Quarter.ToString());
        Assert.AreEqual("180deg", Angle.Half.ToString());
    }

    // ---- Ratio: FR-CORE-063 ----

    [TestMethod]
    [Requirement("FR-CORE-063")]
    [DataRow(12_500, "12.5%")]
    [DataRow(100_000, "100%")]
    [DataRow(-3_333, "-3.333%")]
    [DataRow(0, "0%")]
    [DataRow(1, "0.001%")]
    [DataRow(-1, "-0.001%")]
    [DataRow(50, "0.05%")]
    [DataRow(75_000, "75%")]
    [DataRow(200_000, "200%")]
    [DataRow(-100_000, "-100%")]
    [DataRow(33_333, "33.333%")]
    [DataRow(int.MaxValue, "2147483.647%")]
    [DataRow(int.MinValue, "-2147483.648%")]
    public void Ratio_ToString_IsAPercentWithUpToThreeDecimals(int units, string expected)
    {
        var ratio = new Ratio(units);

        Assert.AreEqual(expected, ratio.ToString());
        Assert.AreEqual(expected, ratio.ToString(null, null));
        Assert.AreEqual(expected, ratio.ToString("G", CultureInfo.InvariantCulture));
        Assert.AreEqual(expected, ratio.ToString("%3", null));
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    [DataRow(12_500, "%0", "13%")]
    [DataRow(12_499, "%0", "12%")]
    [DataRow(-12_500, "%0", "-13%")]
    [DataRow(12_345, "%1", "12.3%")]
    [DataRow(12_345, "%2", "12.35%")]
    [DataRow(-12_345, "%2", "-12.35%")]
    [DataRow(12_345, "%3", "12.345%")]
    [DataRow(12_345, "%9", "12.345%")]
    [DataRow(499, "%0", "0%")]
    [DataRow(-499, "%0", "0%")]
    [DataRow(500, "%0", "1%")]
    public void Ratio_DecimalSuffix_SetsTheMaximumDecimals(int units, string format, string expected)
    {
        Assert.AreEqual(expected, new Ratio(units).ToString(format, null));
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    public void Ratio_Formats_MatchADecimalReference()
    {
        foreach (int units in s_sampleUnits)
        {
            var ratio = new Ratio(units);
            Assert.AreEqual(Reference(units, 1_000, 3, "%"), ratio.ToString(), $"{units} units");
            for (int decimals = 0; decimals <= 9; decimals++)
            {
                string format = "%" + decimals.ToString(CultureInfo.InvariantCulture);
                Assert.AreEqual(Reference(units, 1_000, decimals, "%"), ratio.ToString(format, null), $"{units} units, {format}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    public void Ratio_ToString_MatchesTheNamedConstructors()
    {
        Assert.AreEqual("12.5%", Ratio.FromPercent(12.5).ToString());
        Assert.AreEqual("12.5%", Ratio.FromFraction(0.125).ToString());
        Assert.AreEqual("100%", Ratio.One.ToString());
        Assert.AreEqual("0%", Ratio.Zero.ToString());
    }

    // ---- TryFormat, UTF-8, interfaces (FR-CORE-008) ----

    [TestMethod]
    [Requirement("FR-CORE-008")]
    public void TryFormat_Utf16AndUtf8_WriteTheSameText()
    {
        AssertTryFormat(new Length(158_750), "pt2", "12.5pt");
        AssertTryFormat(new Length(914_400), default, "914400 EMU");
        AssertTryFormat(new Length(-914_400), "E", "-914400");
        AssertTryFormat(new Angle(2_730_000), default, "45.5deg");
        AssertTryFormat(new Angle(-5_400_000), "deg1", "-90deg");
        AssertTryFormat(new Ratio(12_500), default, "12.5%");
        AssertTryFormat(new Ratio(-3_333), "%2", "-3.33%");
    }

    [TestMethod]
    [Requirement("FR-CORE-008")]
    public void TryFormat_DestinationTooSmall_ReturnsFalseAndWritesNothing()
    {
        AssertTooSmall(new Length(158_750), "pt", "12.5pt");
        AssertTooSmall(new Length(914_400), default, "914400 EMU");
        AssertTooSmall(new Angle(2_730_000), default, "45.5deg");
        AssertTooSmall(new Ratio(-3_333), default, "-3.333%");
    }

    [TestMethod]
    [Requirement("FR-CORE-008")]
    public void TryFormat_EmptyDestination_ReturnsFalse()
    {
        Assert.IsFalse(new Length(1).TryFormat(Span<char>.Empty, out int chars, default, null));
        Assert.AreEqual(0, chars);
        Assert.IsFalse(new Angle(1).TryFormat(Span<byte>.Empty, out int bytes, default, null));
        Assert.AreEqual(0, bytes);
    }

    [TestMethod]
    [Requirement("FR-CORE-008")]
    public void Types_ImplementTheFormattingInterfaces()
    {
        Assert.IsInstanceOfType<ISpanFormattable>(new Length(1));
        Assert.IsInstanceOfType<IUtf8SpanFormattable>(new Length(1));
        Assert.IsInstanceOfType<IFormattable>(new Length(1));
        Assert.IsInstanceOfType<ISpanFormattable>(new Angle(1));
        Assert.IsInstanceOfType<IUtf8SpanFormattable>(new Angle(1));
        Assert.IsInstanceOfType<ISpanFormattable>(new Ratio(1));
        Assert.IsInstanceOfType<IUtf8SpanFormattable>(new Ratio(1));

        Assert.AreEqual("12.5pt", FormatThroughInterface(new Length(158_750), "pt"));
        Assert.AreEqual("12.5pt", string.Create(CultureInfo.InvariantCulture, $"{new Length(158_750):pt}"));
        Assert.AreEqual("45.5deg", string.Create(CultureInfo.InvariantCulture, $"{new Angle(2_730_000)}"));
        Assert.AreEqual("12.5%", string.Create(CultureInfo.InvariantCulture, $"{new Ratio(12_500):%1}"));
    }

    // ---- invalid formats ----

    [TestMethod]
    [Requirement("FR-CORE-007")]
    [DataRow("X")]
    [DataRow("g")]
    [DataRow("e")]
    [DataRow("E2")]
    [DataRow("GG")]
    [DataRow("PT")]
    [DataRow("p")]
    [DataRow("pt10")]
    [DataRow("pt-1")]
    [DataRow("ptx")]
    [DataRow("pt 2")]
    [DataRow("em")]
    [DataRow("emu")]
    [DataRow("ft")]
    [DataRow(" ")]
    public void Length_UnsupportedFormat_ThrowsFormatException(string format)
    {
        var length = new Length(1);

        Assert.Throws<FormatException>(() => length.ToString(format, null));
        Assert.Throws<FormatException>(() => length.TryFormat(new char[64], out _, format, null));
        Assert.Throws<FormatException>(() => length.TryFormat(new byte[64], out _, format, null));
    }

    [TestMethod]
    [Requirement("FR-CORE-045")]
    [DataRow("X")]
    [DataRow("g")]
    [DataRow("deg10")]
    [DataRow("degx")]
    [DataRow("deg-1")]
    [DataRow("DEG")]
    [DataRow("d")]
    [DataRow("rad")]
    [DataRow("%")]
    [DataRow("E")]
    public void Angle_UnsupportedFormat_ThrowsFormatException(string format)
    {
        var angle = new Angle(1);

        Assert.Throws<FormatException>(() => angle.ToString(format, null));
        Assert.Throws<FormatException>(() => angle.TryFormat(new char[64], out _, format, null));
        Assert.Throws<FormatException>(() => angle.TryFormat(new byte[64], out _, format, null));
    }

    [TestMethod]
    [Requirement("FR-CORE-063")]
    [DataRow("X")]
    [DataRow("g")]
    [DataRow("P")]
    [DataRow("P2")]
    [DataRow("%10")]
    [DataRow("%x")]
    [DataRow("%-1")]
    [DataRow("pct")]
    [DataRow("1")]
    [DataRow("F")]
    public void Ratio_UnsupportedFormat_ThrowsFormatException(string format)
    {
        var ratio = new Ratio(1);

        Assert.Throws<FormatException>(() => ratio.ToString(format, null));
        Assert.Throws<FormatException>(() => ratio.TryFormat(new char[64], out _, format, null));
        Assert.Throws<FormatException>(() => ratio.TryFormat(new byte[64], out _, format, null));
    }

    // ---- culture independence (FR-CORE-007) ----

    [TestMethod]
    [Requirement("FR-CORE-007")]
    [Requirement("FR-CORE-045")]
    [Requirement("FR-CORE-063")]
    public void Formatting_IgnoresTheProviderAndTheCurrentCulture()
    {
        var hostile = new NumberFormatInfo
        {
            NegativeSign = "~",
            PositiveSign = "!",
            NumberDecimalSeparator = ",",
            NumberGroupSeparator = ".",
            PercentSymbol = "pct",
            PercentDecimalSeparator = ";",
        };
        var hostileCulture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostileCulture.NumberFormat = hostile;

        var length = new Length(-158_750);
        var angle = new Angle(-2_730_000);
        var ratio = new Ratio(-12_500);

        char[] chars = new char[64];
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = hostileCulture;

            foreach (IFormatProvider? provider in new IFormatProvider?[] { null, hostile, hostileCulture, CultureInfo.InvariantCulture })
            {
                Assert.AreEqual("-12.5pt", length.ToString("pt", provider));
                Assert.AreEqual("-158750 EMU", length.ToString(null, provider));
                Assert.AreEqual("-45.5deg", angle.ToString(null, provider));
                Assert.AreEqual("-12.5%", ratio.ToString(null, provider));

                Assert.IsTrue(length.TryFormat(chars, out int written, "pt1", provider));
                Assert.AreEqual("-12.5pt", new string(chars, 0, written));
                Assert.IsTrue(ratio.TryFormat(chars, out written, "%1", provider));
                Assert.AreEqual("-12.5%", new string(chars, 0, written));
            }

            Assert.AreEqual("-158750 EMU", length.ToString());
            Assert.AreEqual("-45.5deg", angle.ToString());
            Assert.AreEqual("-12.5%", ratio.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // ---- allocation (FR-CORE-008) ----

    [TestMethod]
    [Requirement("FR-CORE-008")]
    public void TryFormat_AllocatesNothing()
    {
        char[] chars = new char[64];
        byte[] bytes = new byte[64];

        // Warm up so that JIT and static initialization are not measured.
        Exercise(chars, bytes);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Exercise(chars, bytes);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);

        static void Exercise(char[] chars, byte[] bytes)
        {
            var length = new Length(158_750);
            var angle = new Angle(-2_730_001);
            var ratio = new Ratio(-3_333);

            _ = length.TryFormat(chars, out _, default, null);
            _ = length.TryFormat(chars, out _, "E", null);
            _ = length.TryFormat(chars, out _, "pt2", null);
            _ = length.TryFormat(bytes, out _, "px", null);
            _ = length.TryFormat(bytes, out _, "in9", null);
            _ = length.TryFormat(chars.AsSpan(0, 2), out _, "mm", null);
            _ = new Length(long.MinValue).TryFormat(bytes, out _, default, null);
            _ = angle.TryFormat(chars, out _, default, null);
            _ = angle.TryFormat(bytes, out _, "deg0", null);
            _ = ratio.TryFormat(chars, out _, default, null);
            _ = ratio.TryFormat(bytes, out _, "%1", null);
        }
    }

    // ---- helpers ----

    private static string FormatThroughInterface<T>(T value, string format)
        where T : IFormattable
    {
        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    private static string Reference(long value, long divisor, int decimals, string suffix)
    {
        decimal exact = (decimal)value / divisor;
        decimal rounded = Math.Round(exact, decimals, MidpointRounding.AwayFromZero);
        string text = rounded.ToString("0.#########", CultureInfo.InvariantCulture);
        return (text == "-0" ? "0" : text) + suffix;
    }

    private static void AssertTryFormat<T>(T value, ReadOnlySpan<char> format, string expected)
        where T : ISpanFormattable, IUtf8SpanFormattable
    {
        Span<char> chars = stackalloc char[64];
        Span<byte> bytes = stackalloc byte[64];

        Assert.IsTrue(value.TryFormat(chars, out int charsWritten, format, CultureInfo.InvariantCulture));
        Assert.IsTrue(value.TryFormat(bytes, out int bytesWritten, format, CultureInfo.InvariantCulture));

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
        Assert.AreEqual(charsWritten, bytesWritten);
    }

    private static void AssertTooSmall<T>(T value, ReadOnlySpan<char> format, string expected)
        where T : ISpanFormattable, IUtf8SpanFormattable
    {
        Span<char> chars = stackalloc char[expected.Length];
        Span<byte> bytes = stackalloc byte[expected.Length];

        // Exactly the right size fits.
        Assert.IsTrue(value.TryFormat(chars, out int written, format, null));
        Assert.AreEqual(expected.Length, written);
        Assert.IsTrue(value.TryFormat(bytes, out written, format, null));
        Assert.AreEqual(expected.Length, written);

        // One short does not fit, reports zero and leaves the destination alone.
        chars.Fill('#');
        bytes.Fill((byte)'#');
        Assert.IsFalse(value.TryFormat(chars.Slice(0, expected.Length - 1), out written, format, null));
        Assert.AreEqual(0, written);
        Assert.IsTrue(chars.Slice(0, expected.Length - 1).ToString().All(c => c == '#'));
        Assert.IsFalse(value.TryFormat(bytes.Slice(0, expected.Length - 1), out written, format, null));
        Assert.AreEqual(0, written);
        Assert.IsTrue(bytes.Slice(0, expected.Length - 1).ToArray().All(b => b == (byte)'#'));
    }
}
