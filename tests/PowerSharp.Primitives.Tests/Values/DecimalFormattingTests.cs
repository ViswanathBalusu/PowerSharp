// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DecimalFormattingTests
{
    [TestMethod]
    [Requirement("FR-CORE-303")]
    public void TryFormat_NegativeZeroInEveryScale_WritesZero()
    {
        for (byte scale = 0; scale <= 28; scale++)
        {
            decimal negativeZero = new(0, 0, 0, true, scale);
            decimal positiveZero = new(0, 0, 0, false, scale);

            Assert.AreEqual("0", FormatChars(negativeZero), $"scale {scale}");
            Assert.AreEqual("0", FormatBytes(negativeZero), $"scale {scale}");
            Assert.AreEqual("0", FormatChars(positiveZero), $"scale {scale}");
        }

        Assert.AreEqual("0", FormatChars(-0m));
        Assert.AreEqual("0", FormatChars(decimal.Negate(0.00m)));
        Assert.AreEqual("0", FormatChars(0m * -1m));
    }

    [TestMethod]
    [Requirement("FR-CORE-303")]
    [DataRow("0", "0")]
    [DataRow("1", "1")]
    [DataRow("-1", "-1")]
    [DataRow("1.5", "1.5")]
    [DataRow("-1.5", "-1.5")]
    [DataRow("1.50", "1.5")]
    [DataRow("100", "100")]
    [DataRow("100.00", "100")]
    [DataRow("2.000", "2")]
    [DataRow("0.1", "0.1")]
    [DataRow("0.01", "0.01")]
    [DataRow("-0.01", "-0.01")]
    [DataRow("0.0000001", "0.0000001")]
    [DataRow("0.000000000000000000000000001", "0.000000000000000000000000001")]
    [DataRow("-0.000000000000000000000000001", "-0.000000000000000000000000001")]
    [DataRow("123456.789", "123456.789")]
    [DataRow("10.10", "10.1")]
    [DataRow("1000000000000000000000", "1000000000000000000000")]
    [DataRow("10000000000000000000", "10000000000000000000")]
    [DataRow("9999999999999999999", "9999999999999999999")]
    [DataRow("10000000000000000000.5", "10000000000000000000.5")]
    [DataRow("79228162514264337593543950335", "79228162514264337593543950335")]
    [DataRow("-79228162514264337593543950335", "-79228162514264337593543950335")]
    [DataRow("7.9228162514264337593543950335", "7.9228162514264337593543950335")]
    [DataRow("0.0000000000000000000000000001", "0.0000000000000000000000000001")]
    public void TryFormat_Examples_WriteFixedNotationWithTrimmedFraction(string literal, string expected)
    {
        decimal value = decimal.Parse(literal, NumberStyles.Number, CultureInfo.InvariantCulture);

        Assert.AreEqual(expected, FormatChars(value));
        Assert.AreEqual(expected, FormatBytes(value));
    }

    [TestMethod]
    [Requirement("FR-CORE-303")]
    public void TryFormat_Extremes_WriteEveryDigitWithoutExponent()
    {
        Assert.AreEqual("79228162514264337593543950335", FormatChars(decimal.MaxValue));
        Assert.AreEqual("-79228162514264337593543950335", FormatChars(decimal.MinValue));
        Assert.AreEqual("1", FormatChars(decimal.One));
        Assert.AreEqual("-1", FormatChars(decimal.MinusOne));
        Assert.AreEqual("0.0000000000000000000000000001", FormatChars(new decimal(1, 0, 0, false, 28)));
        Assert.AreEqual("-0.0000000000000000000000000001", FormatChars(new decimal(1, 0, 0, true, 28)));
        Assert.AreEqual("7.9228162514264337593543950335", FormatChars(new decimal(-1, -1, -1, false, 28)));
    }

    [TestMethod]
    [Requirement("FR-CORE-303")]
    public void TryFormat_SameValueInEveryScale_WritesTheSameText()
    {
        // "1.5" followed by k zeros parses to a decimal whose scale is k + 1; the text is "1.5" in every scale.
        for (int zeros = 0; zeros <= 26; zeros++)
        {
            decimal value = decimal.Parse("1.5" + new string('0', zeros), NumberStyles.Number, CultureInfo.InvariantCulture);
            Assert.AreEqual(zeros + 1, (decimal.GetBits(value)[3] >> 16) & 0xFF);
            Assert.AreEqual("1.5", FormatChars(value));
            Assert.AreEqual("1.5", FormatBytes(value));
        }

        Assert.AreEqual("1.5", FormatChars(1.5000000000000000000000000000m));
        Assert.AreEqual("12", FormatChars(12.000000000000000000000000000m));
    }

    [TestMethod]
    [Requirement("FR-CORE-303")]
    public void TryFormat_Output_HasNoPlusSignGroupingExponentOrSurplusZeros()
    {
        Random random = TestRandom.Create();
        for (int i = 0; i < 20_000; i++)
        {
            string text = FormatChars(RandomDecimal(random));

            Assert.IsFalse(text.Contains('+') || text.Contains(',') || text.Contains('E') || text.Contains('e') || text.Contains(' '), text);
            Assert.IsFalse(text.EndsWith('.'), text);
            if (text.Contains('.'))
            {
                Assert.IsFalse(text.EndsWith('0'), text);
            }

            string unsigned = text.TrimStart('-');
            Assert.IsFalse(unsigned.Length > 1 && unsigned[0] == '0' && unsigned[1] != '.', text);
            Assert.IsFalse(text == "-0", text);
            Assert.IsFalse(text.StartsWith("-0.0", StringComparison.Ordinal) && text.All(c => c is '-' or '0' or '.'), text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-303")]
    public void TryFormat_RandomValues_MatchRuntimeInvariantFormattingWithTrimmedFraction()
    {
        Random random = TestRandom.Create();
        for (int i = 0; i < 200_000; i++)
        {
            decimal value = RandomDecimal(random);
            string expected = Canonical(value.ToString(CultureInfo.InvariantCulture));

            Assert.AreEqual(expected, FormatChars(value));
            Assert.AreEqual(expected, FormatBytes(value));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-303")]
    public void TryFormat_RandomValues_RoundTripThroughDecimalParse()
    {
        Random random = TestRandom.Create();
        for (int i = 0; i < 50_000; i++)
        {
            decimal value = RandomDecimal(random);
            string text = FormatChars(value);

            Assert.AreEqual(value, decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture), text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_TooSmallDestinationAtEveryLength_ReturnsFalseAndWritesNothing()
    {
        decimal[] values =
        [
            0m, new decimal(0, 0, 0, true, 9), 1m, -1m, 1.5m, -0.0000000000000000000000000001m, 10000000000000000000.5m,
            decimal.MaxValue, decimal.MinValue, new decimal(-1, -1, -1, true, 28), 0.001m, 123.456m,
        ];
        foreach (decimal value in values)
        {
            string expected = FormatChars(value);
            for (int length = 0; length < expected.Length; length++)
            {
                char[] chars = new char[length];
                Array.Fill(chars, '#');
                byte[] bytes = new byte[length];
                Array.Fill(bytes, (byte)'#');

                Assert.IsFalse(InvariantFormat.TryFormat(value, chars, out int charsWritten), expected);
                Assert.IsFalse(InvariantFormat.TryFormat(value, bytes, out int bytesWritten), expected);

                Assert.AreEqual(0, charsWritten);
                Assert.AreEqual(0, bytesWritten);
                Assert.IsTrue(chars.All(c => c == '#'));
                Assert.IsTrue(bytes.All(b => b == (byte)'#'));
            }

            char[] exactChars = new char[expected.Length];
            byte[] exactBytes = new byte[expected.Length];
            Assert.IsTrue(InvariantFormat.TryFormat(value, exactChars, out int exactCharsWritten));
            Assert.IsTrue(InvariantFormat.TryFormat(value, exactBytes, out int exactBytesWritten));
            Assert.AreEqual(expected.Length, exactCharsWritten);
            Assert.AreEqual(expected.Length, exactBytesWritten);
            Assert.AreEqual(expected, new string(exactChars));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_Decimal_AllocatesNothing()
    {
        char[] chars = new char[48];
        byte[] bytes = new byte[48];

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
            _ = InvariantFormat.TryFormat(decimal.MinValue, chars, out _);
            _ = InvariantFormat.TryFormat(decimal.MaxValue, bytes, out _);
            _ = InvariantFormat.TryFormat(-0.0000000000000000000000000001m, chars, out _);
            _ = InvariantFormat.TryFormat(123.450m, bytes, out _);
            _ = InvariantFormat.TryFormat(0m, chars.AsSpan(0, 0), out _);
        }
    }

    private static decimal RandomDecimal(Random random)
    {
        // Random width of the coefficient so that every digit count and every scale occur often.
        int bits = random.Next(0, 97);
        uint low = bits >= 32 ? (uint)random.NextInt64(0, 1L << 32) : (uint)random.NextInt64(0, 1L << bits);
        uint middle = bits >= 64 ? (uint)random.NextInt64(0, 1L << 32) : bits > 32 ? (uint)random.NextInt64(0, 1L << (bits - 32)) : 0;
        uint high = bits > 64 ? (uint)random.NextInt64(0, 1L << (bits - 64)) : 0;
        if (high > 0x7FFF_FFFF)
        {
            high = 0x7FFF_FFFF;
        }

        byte scale = (byte)random.Next(0, 29);

        // Trailing zeros in the coefficient exercise the trimming.
        decimal value = new((int)low, (int)middle, (int)high, random.Next(2) == 0, scale);
        return random.Next(4) == 0 ? decimal.Round(value, random.Next(0, 5)) : value;
    }

    /// <summary>Applies the documented differences to the runtime text: trailing fraction zeros and a sign on zero are dropped.</summary>
    private static string Canonical(string runtimeText)
    {
        string text = runtimeText;
        if (text.Contains('.'))
        {
            text = text.TrimEnd('0').TrimEnd('.');
        }

        return text is "-0" or "" or "-" ? "0" : text;
    }

    private static string FormatChars(decimal value)
    {
        Span<char> chars = stackalloc char[48];
        Assert.IsTrue(InvariantFormat.TryFormat(value, chars, out int written));
        return chars.Slice(0, written).ToString();
    }

    private static string FormatBytes(decimal value)
    {
        Span<byte> bytes = stackalloc byte[48];
        Assert.IsTrue(InvariantFormat.TryFormat(value, bytes, out int written));
        return Encoding.UTF8.GetString(bytes.Slice(0, written));
    }
}
