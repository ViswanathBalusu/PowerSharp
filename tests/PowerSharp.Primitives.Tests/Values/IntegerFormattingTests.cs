// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class IntegerFormattingTests
{
    private static readonly long[] s_boundaryValues =
    [
        0, 1, -1, 9, 10, 11, -9, -10, -11, 99, 100, 101, 999, 1000, 9999, 10000,
        int.MaxValue, int.MinValue, (long)int.MaxValue + 1, (long)int.MinValue - 1,
        uint.MaxValue, (long)uint.MaxValue + 1,
        999_999_999_999_999_999, 1_000_000_000_000_000_000, 1_000_000_000_000_000_001,
        long.MaxValue, long.MaxValue - 1, long.MinValue, long.MinValue + 1,
        -999_999_999_999_999_999, -1_000_000_000_000_000_000, -9_223_372_036_854_775_807,
    ];

    [TestMethod]
    [Requirement("FR-CORE-301")]
    [DataRow(0L, "0")]
    [DataRow(7L, "7")]
    [DataRow(-7L, "-7")]
    [DataRow(914400L, "914400")]
    [DataRow(-914400L, "-914400")]
    [DataRow(1234567890123L, "1234567890123")]
    [DataRow(int.MaxValue, "2147483647")]
    [DataRow(int.MinValue, "-2147483648")]
    [DataRow(long.MaxValue, "9223372036854775807")]
    [DataRow(long.MinValue, "-9223372036854775808")]
    public void TryFormat_Long_WritesInvariantDigits(long value, string expected)
    {
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        Assert.IsTrue(InvariantFormat.TryFormat(value, chars, out int charsWritten));
        Assert.IsTrue(InvariantFormat.TryFormat(value, bytes, out int bytesWritten));

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
    }

    [TestMethod]
    [Requirement("FR-CORE-301")]
    [DataRow(0, "0")]
    [DataRow(-1, "-1")]
    [DataRow(42, "42")]
    [DataRow(int.MaxValue, "2147483647")]
    [DataRow(int.MinValue, "-2147483648")]
    public void TryFormat_Int_WritesInvariantDigits(int value, string expected)
    {
        Span<char> chars = stackalloc char[16];
        Span<byte> bytes = stackalloc byte[16];

        Assert.IsTrue(InvariantFormat.TryFormat(value, chars, out int charsWritten));
        Assert.IsTrue(InvariantFormat.TryFormat(value, bytes, out int bytesWritten));

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
        Assert.AreEqual(charsWritten, bytesWritten);
    }

    [TestMethod]
    [Requirement("FR-CORE-301")]
    public void TryFormat_BoundaryValues_MatchRuntimeInvariantFormatting()
    {
        foreach (long value in s_boundaryValues)
        {
            AssertLongMatchesRuntime(value);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-301")]
    public void TryFormat_EveryPowerOfTenAndNeighbors_MatchRuntimeInvariantFormatting()
    {
        long power = 1;
        for (int exponent = 0; exponent <= 18; exponent++)
        {
            foreach (long delta in new long[] { -1, 0, 1 })
            {
                AssertLongMatchesRuntime(power + delta);
                AssertLongMatchesRuntime(-(power + delta));
            }

            if (exponent < 18)
            {
                power *= 10;
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-301")]
    public void TryFormat_SmallRange_MatchesRuntimeInvariantFormatting()
    {
        for (int value = -20_000; value <= 20_000; value++)
        {
            AssertLongMatchesRuntime(value);
            AssertIntMatchesRuntime(value);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-301")]
    public void TryFormat_RandomValues_MatchRuntimeInvariantFormatting()
    {
        Random random = TestRandom.Create();
        byte[] buffer = new byte[8];
        for (int i = 0; i < 200_000; i++)
        {
            random.NextBytes(buffer);

            // Shift by a random amount so that every digit count from 1 to 19 occurs often.
            int bits = random.Next(1, 65);
            long value = BitConverter.ToInt64(buffer, 0);
            if (bits < 64)
            {
                value >>= 64 - bits;
            }

            AssertLongMatchesRuntime(value);
            AssertIntMatchesRuntime((int)value);
            AssertIntMatchesRuntime(random.Next(int.MinValue, int.MaxValue));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-301")]
    public void TryFormat_Long_HasNoPlusSignLeadingZerosGroupingOrExponent()
    {
        Span<char> chars = stackalloc char[32];
        foreach (long value in s_boundaryValues)
        {
            Assert.IsTrue(InvariantFormat.TryFormat(value, chars, out int written));
            string text = chars.Slice(0, written).ToString();
            string digits = text.TrimStart('-');

            Assert.IsFalse(text.Contains('+'), text);
            Assert.IsFalse(digits.Length > 1 && digits[0] == '0', text);
            foreach (char c in digits)
            {
                Assert.IsTrue(c is >= '0' and <= '9', text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_Long_TooSmallDestinationAtEveryLength_ReturnsFalseAndWritesNothing()
    {
        foreach (long value in s_boundaryValues)
        {
            string expected = value.ToString(CultureInfo.InvariantCulture);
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
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_Long_ExactFitDestination_SucceedsAndLeavesTheRestUntouched()
    {
        foreach (long value in s_boundaryValues)
        {
            string expected = value.ToString(CultureInfo.InvariantCulture);
            char[] chars = new char[expected.Length + 3];
            Array.Fill(chars, '#');
            byte[] bytes = new byte[expected.Length + 3];
            Array.Fill(bytes, (byte)'#');

            Assert.IsTrue(InvariantFormat.TryFormat(value, chars.AsSpan(0, expected.Length), out int charsWritten));
            Assert.IsTrue(InvariantFormat.TryFormat(value, bytes.AsSpan(0, expected.Length), out int bytesWritten));

            Assert.AreEqual(expected.Length, charsWritten);
            Assert.AreEqual(expected.Length, bytesWritten);
            Assert.AreEqual(expected, new string(chars, 0, expected.Length));
            Assert.IsTrue(chars.AsSpan(expected.Length).ToArray().All(c => c == '#'));
            Assert.IsTrue(bytes.AsSpan(expected.Length).ToArray().All(b => b == (byte)'#'));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_Int_TooSmallDestinationAtEveryLength_ReturnsFalse()
    {
        foreach (int value in new[] { 0, 5, -5, 12345, int.MaxValue, int.MinValue })
        {
            string expected = value.ToString(CultureInfo.InvariantCulture);
            for (int length = 0; length < expected.Length; length++)
            {
                Assert.IsFalse(InvariantFormat.TryFormat(value, new char[length], out int charsWritten));
                Assert.IsFalse(InvariantFormat.TryFormat(value, new byte[length], out int bytesWritten));
                Assert.AreEqual(0, charsWritten);
                Assert.AreEqual(0, bytesWritten);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_EmptyDestination_ReturnsFalse()
    {
        Assert.IsFalse(InvariantFormat.TryFormat(0L, Span<char>.Empty, out int charsWritten));
        Assert.IsFalse(InvariantFormat.TryFormat(0L, Span<byte>.Empty, out int bytesWritten));
        Assert.AreEqual(0, charsWritten);
        Assert.AreEqual(0, bytesWritten);
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_Integers_AllocateNothing()
    {
        char[] chars = new char[32];
        byte[] bytes = new byte[32];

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
            _ = InvariantFormat.TryFormat(long.MinValue, chars, out _);
            _ = InvariantFormat.TryFormat(long.MaxValue, bytes, out _);
            _ = InvariantFormat.TryFormat(int.MinValue, chars, out _);
            _ = InvariantFormat.TryFormat(-123, bytes, out _);
            _ = InvariantFormat.TryFormat(0, chars.AsSpan(0, 0), out _);
        }
    }

    private static void AssertLongMatchesRuntime(long value)
    {
        string expected = value.ToString(CultureInfo.InvariantCulture);
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        Assert.IsTrue(InvariantFormat.TryFormat(value, chars, out int charsWritten), expected);
        Assert.IsTrue(InvariantFormat.TryFormat(value, bytes, out int bytesWritten), expected);

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
    }

    private static void AssertIntMatchesRuntime(int value)
    {
        string expected = value.ToString(CultureInfo.InvariantCulture);
        Span<char> chars = stackalloc char[16];
        Span<byte> bytes = stackalloc byte[16];

        Assert.IsTrue(InvariantFormat.TryFormat(value, chars, out int charsWritten), expected);
        Assert.IsTrue(InvariantFormat.TryFormat(value, bytes, out int bytesWritten), expected);

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
    }
}
