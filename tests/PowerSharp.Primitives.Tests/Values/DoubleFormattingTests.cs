// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using PowerSharp.Primitives.Tests.Numerics;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// Shortest round-trip formatting of <see cref="double"/> and <c>xsd:float</c> values and the layout of spec 04
/// section 6.12 (T04.06.02). Every text is parsed back with the runtime's correctly rounded invariant parser and must
/// give the same bits; its digits are compared with the runtime's <c>"R"</c> output, which is also the shortest
/// round-trip form since .NET Core 3.0 but is used here only as an independent oracle. ShortestDigitsTests checks
/// the digit generation against an exact <see cref="System.Numerics.BigInteger"/> reference as well.
/// </summary>
// Its tests use every processor themselves; beside them, small tests of other classes got none for ten seconds.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class DoubleFormattingTests
{
    private const int Partitions = 32;
    private const int MaxReportedFailures = 10;

    private static readonly double[] s_edgeValues =
    [
        double.Epsilon, 2 * double.Epsilon, 3 * double.Epsilon, 2.225073858507201E-308, 2.2250738585072014E-308,
        2.2250738585072019E-308, double.MaxValue, Math.BitDecrement(double.MaxValue), 1e23, 8.41e21, 5.0e-324,
        9007199254740992, 9007199254740994, 9007199254740996, 18014398509481984, 4.35, 0.3, 0.1, 0.2,
        0.30000000000000004, 1.0 / 3, 2.0 / 3, 100.0 / 3, Math.PI, Math.E, 1e-7, 9.999999999999999e-8, 1e-8,
        1e20, 99999999999999990000.0, 1e21, 1e22, 123456789012345678, 9.5367431640625e-7, 2.9802322387695312e-8,
        1.7976931348623157e308, 4.9406564584124654e-324, 1.9156918820264798e-56, 6.6564021122018745e+264,
        4.91e-6, 5.547e-6, 2.98023223876953125e-8, 9.0071992547409915e15, 5.764607523034235e39,
    ];

    // ---- Layout of spec 04 section 6.12 -------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-302")]
    [Requirement("FR-CORE-304")]
    [DataRow(0.0, DoubleField.XsdDouble, "0")]
    [DataRow(-0.0, DoubleField.XsdDouble, "0")]
    [DataRow(1.0, DoubleField.XsdDouble, "1")]
    [DataRow(-1.0, DoubleField.XsdDouble, "-1")]
    [DataRow(10.0, DoubleField.XsdDouble, "10")]
    [DataRow(100.0, DoubleField.XsdDouble, "100")]
    [DataRow(-1.5, DoubleField.XsdDouble, "-1.5")]
    [DataRow(0.000001, DoubleField.XsdDouble, "0.000001")]
    [DataRow(123.5, DoubleField.XsdDouble, "123.5")]
    [DataRow(1e20, DoubleField.XsdDouble, "100000000000000000000")]
    [DataRow(1.5e-8, DoubleField.XsdDouble, "1.5E-8")]
    [DataRow(1e21, DoubleField.XsdDouble, "1E21")]
    [DataRow(-1e21, DoubleField.XsdDouble, "-1E21")]
    [DataRow(1e-7, DoubleField.XsdDouble, "0.0000001")]
    [DataRow(-1.2345e-7, DoubleField.XsdDouble, "-0.00000012345")]
    [DataRow(9.5e-8, DoubleField.XsdDouble, "9.5E-8")]
    [DataRow(1e-8, DoubleField.XsdDouble, "1E-8")]
    [DataRow(1e22, DoubleField.XsdDouble, "1E22")]
    [DataRow(1e23, DoubleField.XsdDouble, "1E23")]
    [DataRow(0.3, DoubleField.XsdDouble, "0.3")]
    [DataRow(0.30000000000000004, DoubleField.XsdDouble, "0.30000000000000004")]
    [DataRow(1.0 / 3, DoubleField.XsdDouble, "0.3333333333333333")]
    [DataRow(2.0 / 3, DoubleField.XsdDouble, "0.6666666666666666")]
    [DataRow(100.0 / 3, DoubleField.XsdDouble, "33.333333333333336")]
    [DataRow(Math.PI, DoubleField.XsdDouble, "3.141592653589793")]
    [DataRow(123456.789, DoubleField.XsdDouble, "123456.789")]
    [DataRow(9007199254740993.0, DoubleField.XsdDouble, "9007199254740992")]
    [DataRow(9007199254740994.0, DoubleField.XsdDouble, "9007199254740994")]
    [DataRow(9223372036854775807.0, DoubleField.XsdDouble, "9223372036854776000")]
    [DataRow(1.2345678901234568e20, DoubleField.XsdDouble, "123456789012345680000")]
    [DataRow(1.2345678901234568e21, DoubleField.XsdDouble, "1.2345678901234568E21")]
    [DataRow(0.10000000149011612, DoubleField.XsdDouble, "0.10000000149011612")]
    [DataRow(5e-324, DoubleField.XsdDouble, "5E-324")]
    [DataRow(-5e-324, DoubleField.XsdDouble, "-5E-324")]
    [DataRow(1e-323, DoubleField.XsdDouble, "1E-323")]
    [DataRow(2.225073858507201E-308, DoubleField.XsdDouble, "2.225073858507201E-308")]
    [DataRow(2.2250738585072014E-308, DoubleField.XsdDouble, "2.2250738585072014E-308")]
    [DataRow(double.MaxValue, DoubleField.XsdDouble, "1.7976931348623157E308")]
    [DataRow(-double.MaxValue, DoubleField.XsdDouble, "-1.7976931348623157E308")]
    [DataRow(1e100, DoubleField.XsdDouble, "1E100")]
    [DataRow(1.5e300, DoubleField.XsdDouble, "1.5E300")]
    [DataRow(double.NaN, DoubleField.XsdDouble, "NaN")]
    [DataRow(double.PositiveInfinity, DoubleField.XsdDouble, "INF")]
    [DataRow(double.NegativeInfinity, DoubleField.XsdDouble, "-INF")]
    [DataRow(0.0, DoubleField.XsdFloat, "0")]
    [DataRow(-0.0, DoubleField.XsdFloat, "0")]
    [DataRow(0.1, DoubleField.XsdFloat, "0.1")]
    [DataRow(0.10000000149011612, DoubleField.XsdFloat, "0.1")]
    [DataRow(0.30000000000000004, DoubleField.XsdFloat, "0.3")]
    [DataRow(1.0 / 3, DoubleField.XsdFloat, "0.33333334")]
    [DataRow(1234.5678, DoubleField.XsdFloat, "1234.5677")]
    [DataRow(16777217.0, DoubleField.XsdFloat, "16777216")]
    [DataRow(1e20, DoubleField.XsdFloat, "100000000000000000000")]
    [DataRow(1e21, DoubleField.XsdFloat, "1E21")]
    [DataRow(1.5e-8, DoubleField.XsdFloat, "1.5E-8")]
    [DataRow(3.4028234663852886E+38, DoubleField.XsdFloat, "3.4028235E38")]
    [DataRow(1.1754943508222875E-38, DoubleField.XsdFloat, "1.1754944E-38")]
    [DataRow(1.401298464324817E-45, DoubleField.XsdFloat, "1E-45")]
    [DataRow(-1.401298464324817E-45, DoubleField.XsdFloat, "-1E-45")]
    [DataRow(1e-46, DoubleField.XsdFloat, "0")]
    [DataRow(-1e-46, DoubleField.XsdFloat, "0")]
    [DataRow(1e39, DoubleField.XsdFloat, "INF")]
    [DataRow(-1e39, DoubleField.XsdFloat, "-INF")]
    [DataRow(double.MaxValue, DoubleField.XsdFloat, "INF")]
    [DataRow(double.NaN, DoubleField.XsdFloat, "NaN")]
    [DataRow(double.PositiveInfinity, DoubleField.XsdFloat, "INF")]
    [DataRow(double.NegativeInfinity, DoubleField.XsdFloat, "-INF")]
    [DataRow(0.0, DoubleField.XsdDecimal, "0")]
    [DataRow(-0.0, DoubleField.XsdDecimal, "0")]
    [DataRow(1.5, DoubleField.XsdDecimal, "1.5")]
    [DataRow(123.5, DoubleField.XsdDecimal, "123.5")]
    [DataRow(1e-7, DoubleField.XsdDecimal, "0.0000001")]
    [DataRow(1.5e-8, DoubleField.XsdDecimal, "0.000000015")]
    [DataRow(-2.5e-10, DoubleField.XsdDecimal, "-0.00000000025")]
    [DataRow(1e21, DoubleField.XsdDecimal, "1000000000000000000000")]
    [DataRow(1e23, DoubleField.XsdDecimal, "100000000000000000000000")]
    [DataRow(1.2345678901234568e21, DoubleField.XsdDecimal, "1234567890123456800000")]
    [DataRow(0.30000000000000004, DoubleField.XsdDecimal, "0.30000000000000004")]
    [DataRow(double.NaN, DoubleField.XsdDecimal, "0")]
    [DataRow(double.PositiveInfinity, DoubleField.XsdDecimal, "0")]
    [DataRow(double.NegativeInfinity, DoubleField.XsdDecimal, "0")]
    public void TryFormat_GoldenTable_WritesTheTextOfSection612(double value, DoubleField field, string expected)
    {
        Span<char> chars = stackalloc char[InvariantFormat.MaxDoubleFixedLength];
        Span<byte> bytes = stackalloc byte[InvariantFormat.MaxDoubleFixedLength];

        bool charsResult = InvariantFormat.TryFormat(value, field, chars, out int charsWritten);
        bool bytesResult = InvariantFormat.TryFormat(value, field, bytes, out int bytesWritten);

        Assert.IsTrue(charsResult);
        Assert.IsTrue(bytesResult);
        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
    }

    [TestMethod]
    [Requirement("FR-CORE-303")]
    [DataRow(5e-324, "0.", 323, "5")]
    [DataRow(-5e-324, "-0.", 323, "5")]
    [DataRow(2.2250738585072014E-308, "0.", 307, "22250738585072014")]
    [DataRow(double.MaxValue, "17976931348623157", 292, "")]
    [DataRow(-double.MaxValue, "-17976931348623157", 292, "")]
    [DataRow(1e300, "1", 300, "")]
    public void TryFormat_XsdDecimalExtremes_WriteFixedNotationWithoutExponent(double value, string prefix, int zeros, string suffix)
    {
        string expected = prefix + new string('0', zeros) + suffix;
        char[] chars = new char[InvariantFormat.MaxDoubleFixedLength];

        bool result = InvariantFormat.TryFormat(value, DoubleField.XsdDecimal, chars, out int written);

        Assert.IsTrue(result);
        Assert.AreEqual(expected, new string(chars, 0, written));
        Assert.IsTrue(written <= InvariantFormat.MaxDoubleFixedLength);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(ParseRuntime(expected)));
    }

    [TestMethod]
    [Requirement("FR-CORE-302")]
    public void TryFormat_LongestTexts_FitTheDocumentedMaximumLengths()
    {
        double[] longest = [-1.2345678901234567e-7, -1.2345678901234567e20, -1.2345678901234567e-300, -5e-324];
        Span<char> chars = stackalloc char[InvariantFormat.MaxDoubleFixedLength + 8];

        int maxDouble = 0;
        int maxDecimal = 0;
        foreach (double value in longest)
        {
            Assert.IsTrue(InvariantFormat.TryFormat(value, DoubleField.XsdDouble, chars, out int written));
            maxDouble = Math.Max(maxDouble, written);
            Assert.IsTrue(InvariantFormat.TryFormat(value, DoubleField.XsdDecimal, chars, out written));
            maxDecimal = Math.Max(maxDecimal, written);
        }

        Assert.AreEqual(InvariantFormat.MaxDoubleLength, maxDouble);
        Assert.AreEqual(InvariantFormat.MaxDoubleFixedLength, maxDecimal);
    }

    // ---- Round trip and agreement with the runtime ----------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-302")]
    public void TryFormat_EdgeValues_RoundTripAndMatchRuntimeShortestDigits()
    {
        List<string> failures = [];
        Buffers buffers = new();
        foreach (double value in s_edgeValues)
        {
            foreach (double candidate in new[] { value, -value, Math.BitIncrement(value), Math.BitDecrement(value) })
            {
                AddFailure(failures, CheckDouble(candidate, buffers));
                AddFailure(failures, CheckSingle((float)candidate, buffers));
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [Requirement("FR-CORE-302")]
    public void TryFormat_EveryPowerOfTwoAndItsNeighbors_RoundTripAndMatchRuntimeShortestDigits()
    {
        List<string> failures = [];
        Buffers buffers = new();
        for (int exponent = -1074; exponent <= 1023; exponent++)
        {
            double power = Math.ScaleB(1.0, exponent);
            AddFailure(failures, CheckDouble(power, buffers));
            AddFailure(failures, CheckDouble(Math.BitIncrement(power), buffers));
            AddFailure(failures, CheckDouble(Math.BitDecrement(power), buffers));
            if (exponent is >= -149 and <= 127)
            {
                float single = MathF.ScaleB(1.0f, exponent);
                AddFailure(failures, CheckSingle(single, buffers));
                AddFailure(failures, CheckSingle(MathF.BitIncrement(single), buffers));
                AddFailure(failures, CheckSingle(MathF.BitDecrement(single), buffers));
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [Requirement("FR-CORE-302")]
    public void TryFormat_EveryPowerOfTenAndItsNeighbors_RoundTripAndMatchRuntimeShortestDigits()
    {
        List<string> failures = [];
        Buffers buffers = new();
        for (int exponent = -324; exponent <= 308; exponent++)
        {
            double power = ParseRuntime("1E" + exponent.ToString(CultureInfo.InvariantCulture));
            if (power == 0)
            {
                continue;
            }

            AddFailure(failures, CheckDouble(power, buffers));
            AddFailure(failures, CheckDouble(Math.BitIncrement(power), buffers));
            AddFailure(failures, CheckDouble(Math.BitDecrement(power), buffers));
            AddFailure(failures, CheckSingle((float)power, buffers));
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [Requirement("FR-CORE-302")]
    public void TryFormat_ExtremeMantissasOfEveryBinade_RoundTripAndMatchRuntimeShortestDigits()
    {
        ulong[] mantissas = [0, 1, 2, 3, 0x8000000000000, 0xFFFFFFFFFFFFF, 0xFFFFFFFFFFFFE, 0x5555555555555, 0xAAAAAAAAAAAAA];
        uint[] singleMantissas = [0, 1, 2, 3, 0x400000, 0x7FFFFF, 0x7FFFFE, 0x555555, 0x2AAAAA];
        List<string> failures = [];
        Buffers buffers = new();
        for (ulong biased = 0; biased <= 2046; biased++)
        {
            foreach (ulong mantissa in mantissas)
            {
                double value = BitConverter.UInt64BitsToDouble((biased << 52) | mantissa);
                if (value != 0)
                {
                    AddFailure(failures, CheckDouble(value, buffers));
                }
            }
        }

        for (uint biased = 0; biased <= 254; biased++)
        {
            foreach (uint mantissa in singleMantissas)
            {
                float value = BitConverter.UInt32BitsToSingle((biased << 23) | mantissa);
                if (value != 0)
                {
                    AddFailure(failures, CheckSingle(value, buffers));
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [Requirement("FR-CORE-302")]
    public void TryFormat_DecimalsOfUpToFifteenDigits_WriteBackTheirOwnDigits()
    {
        // Every decimal of at most 15 significant digits survives a trip through a double, so the shortest digits
        // of the parsed value are exactly the digits that were parsed.
        Random random = TestRandom.Create();
        Span<char> chars = stackalloc char[InvariantFormat.MaxDoubleLength];
        for (int i = 0; i < 100_000; i++)
        {
            int digitCount = random.Next(1, 16);
            long digits = random.NextInt64((long)Math.Pow(10, digitCount - 1), (long)Math.Pow(10, digitCount));
            while (digits % 10 == 0)
            {
                digits /= 10;
            }

            int exponent = random.Next(-307, 290);
            string literal = digits.ToString(CultureInfo.InvariantCulture) + "E" + exponent.ToString(CultureInfo.InvariantCulture);
            double value = ParseRuntime(literal);

            Assert.IsTrue(InvariantFormat.TryFormat(value, DoubleField.XsdDouble, chars, out int written));
            (string ourDigits, int ourPoint) = Decompose(chars.Slice(0, written));

            Assert.AreEqual(digits.ToString(CultureInfo.InvariantCulture), ourDigits, literal);
            Assert.AreEqual(exponent + CountDigits(digits), ourPoint, literal);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-302")]
    public void TryFormat_TwoHundredThousandRandomValues_RoundTripAndMatchRuntimeShortestDigits()
    {
        string[] failures = RunRandom(200_000, single: false);
        string[] singleFailures = RunRandom(200_000, single: true);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
        Assert.IsEmpty(singleFailures, string.Join(Environment.NewLine, singleFailures));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-CORE-302")]
    public void TryFormat_TenMillionRandomDoubles_RoundTripAndMatchRuntimeShortestDigits()
    {
        string[] failures = RunRandom(10_000_000, single: false);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-CORE-302")]
    public void TryFormat_TenMillionRandomFloats_RoundTripAndMatchRuntimeShortestDigits()
    {
        string[] failures = RunRandom(10_000_000, single: true);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-CORE-302")]
    public void TryFormat_EveryFloatOfFourRandomBinadesAndAllSubnormals_RoundTripAndMatchRuntimeShortestDigits()
    {
        Random random = TestRandom.Create();
        uint[] binades = [0, (uint)random.Next(1, 255), (uint)random.Next(1, 255), (uint)random.Next(1, 255), (uint)random.Next(1, 255)];
        ConcurrentQueue<string> failures = new();
        foreach (uint binade in binades)
        {
            Parallel.For(0, Partitions, partition =>
            {
                Buffers buffers = new();
                uint count = (1U << 23) / Partitions;
                uint start = (binade << 23) + ((uint)partition * count);
                for (uint bits = start; bits < start + count; bits++)
                {
                    float value = BitConverter.UInt32BitsToSingle(bits);
                    if (value != 0)
                    {
                        Report(failures, CheckSingle(value, buffers));
                    }
                }
            });
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    // ---- Destination handling and allocation -----------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_TooSmallDestinationAtEveryLength_ReturnsFalseAndWritesNothing()
    {
        double[] values = [0.0, 1.5, -1.5e-8, double.MaxValue, 5e-324, double.NaN, double.NegativeInfinity, 123456.789];
        foreach (DoubleField field in Enum.GetValues<DoubleField>())
        {
            foreach (double value in values)
            {
                string expected = Format(value, field);
                for (int length = 0; length < expected.Length; length++)
                {
                    char[] chars = new char[length];
                    Array.Fill(chars, '#');
                    byte[] bytes = new byte[length];
                    Array.Fill(bytes, (byte)'#');

                    Assert.IsFalse(InvariantFormat.TryFormat(value, field, chars, out int charsWritten), expected);
                    Assert.IsFalse(InvariantFormat.TryFormat(value, field, bytes, out int bytesWritten), expected);

                    Assert.AreEqual(0, charsWritten);
                    Assert.AreEqual(0, bytesWritten);
                    Assert.IsTrue(chars.All(c => c == '#'));
                    Assert.IsTrue(bytes.All(b => b == (byte)'#'));
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_ExactFitDestination_SucceedsAndLeavesTheRestUntouched()
    {
        double[] values = [0.0, 1.5, -1.5e-8, double.MaxValue, 5e-324, double.NaN, double.NegativeInfinity, 123456.789];
        foreach (DoubleField field in Enum.GetValues<DoubleField>())
        {
            foreach (double value in values)
            {
                string expected = Format(value, field);
                char[] chars = new char[expected.Length + 3];
                Array.Fill(chars, '#');
                byte[] bytes = new byte[expected.Length + 3];
                Array.Fill(bytes, (byte)'#');

                Assert.IsTrue(InvariantFormat.TryFormat(value, field, chars.AsSpan(0, expected.Length), out int charsWritten));
                Assert.IsTrue(InvariantFormat.TryFormat(value, field, bytes.AsSpan(0, expected.Length), out int bytesWritten));

                Assert.AreEqual(expected.Length, charsWritten);
                Assert.AreEqual(expected.Length, bytesWritten);
                Assert.AreEqual(expected, new string(chars, 0, expected.Length));
                Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes, 0, expected.Length));
                Assert.IsTrue(chars.AsSpan(expected.Length).ToArray().All(c => c == '#'));
                Assert.IsTrue(bytes.AsSpan(expected.Length).ToArray().All(b => b == (byte)'#'));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_Doubles_AllocateNothing()
    {
        char[] chars = new char[InvariantFormat.MaxDoubleFixedLength];
        byte[] bytes = new byte[InvariantFormat.MaxDoubleFixedLength];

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
            _ = InvariantFormat.TryFormat(0.30000000000000004, DoubleField.XsdDouble, chars, out _);
            _ = InvariantFormat.TryFormat(-1.5e-8, DoubleField.XsdDouble, bytes, out _);
            _ = InvariantFormat.TryFormat(double.MaxValue, DoubleField.XsdDecimal, chars, out _);
            _ = InvariantFormat.TryFormat(5e-324, DoubleField.XsdDecimal, bytes, out _);
            _ = InvariantFormat.TryFormat(0.1, DoubleField.XsdFloat, chars, out _);
            _ = InvariantFormat.TryFormat(double.NaN, DoubleField.XsdDouble, bytes, out _);
            _ = InvariantFormat.TryFormat(123.5, DoubleField.XsdDouble, chars.AsSpan(0, 1), out _);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-302")]
    [DataRow(-1)]
    [DataRow(3)]
    [DataRow(int.MaxValue)]
    public void TryFormat_UndefinedField_ThrowsArgumentOutOfRange(int field)
    {
        char[] chars = new char[32];
        byte[] bytes = new byte[32];

        ArgumentOutOfRangeException charsException = Assert.Throws<ArgumentOutOfRangeException>(() => InvariantFormat.TryFormat(1.0, (DoubleField)field, chars, out _));
        ArgumentOutOfRangeException bytesException = Assert.Throws<ArgumentOutOfRangeException>(() => InvariantFormat.TryFormat(1.0, (DoubleField)field, bytes, out _));

        Assert.AreEqual("field", charsException.ParamName);
        Assert.AreEqual("field", bytesException.ParamName);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    private static string[] RunRandom(int count, bool single, [CallerMemberName] string? test = null)
    {
        ulong seed = (ulong)TestRandom.Create(test).NextInt64();
        ConcurrentQueue<string> failures = new();
        Parallel.For(0, Partitions, partition =>
        {
            SplitMix64 rng = new(seed + ((ulong)partition * 0x1000193UL));
            Buffers buffers = new();
            for (int i = 0; i < count / Partitions; i++)
            {
                if (single)
                {
                    float value = RandomSingle(rng, i);
                    if (float.IsFinite(value) && value != 0)
                    {
                        Report(failures, CheckSingle(value, buffers));
                    }
                }
                else
                {
                    double value = RandomDouble(rng, i);
                    if (double.IsFinite(value) && value != 0)
                    {
                        Report(failures, CheckDouble(value, buffers));
                    }
                }
            }
        });

        return [.. failures];
    }

    /// <summary>Random doubles from four distributions: any bit pattern, fixed-notation magnitudes, subnormals and short decimals.</summary>
    private static double RandomDouble(SplitMix64 rng, int index)
    {
        switch (index & 3)
        {
            case 0:
                return BitConverter.UInt64BitsToDouble(rng.Next());
            case 1:
                return Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(100) - 30) * (rng.NextBool() ? 1 : -1);
            case 2:
                return BitConverter.UInt64BitsToDouble(rng.Next() & 0x800FFFFFFFFFFFFFUL);
            default:
                {
                    double digits = rng.NextInt(1_000_000) + 1;
                    return digits * Math.Pow(10, rng.NextInt(60) - 30);
                }
        }
    }

    /// <summary>Random floats: any bit pattern, fixed-notation magnitudes and subnormals.</summary>
    private static float RandomSingle(SplitMix64 rng, int index)
    {
        switch (index % 3)
        {
            case 0:
                return BitConverter.UInt32BitsToSingle((uint)rng.Next());
            case 1:
                return MathF.ScaleB(1.0f + (float)rng.NextUnit(), rng.NextInt(100) - 30) * (rng.NextBool() ? 1 : -1);
            default:
                return BitConverter.UInt32BitsToSingle((uint)rng.Next() & 0x807FFFFFU);
        }
    }

    /// <summary>
    /// Checks a finite, non-zero double for <see cref="DoubleField.XsdDouble"/> and <see cref="DoubleField.XsdDecimal"/>:
    /// the text round-trips, its digits and decimal point equal those of the runtime's "R" output, the layout follows
    /// section 6.12, and the UTF-8 form equals the UTF-16 form.
    /// </summary>
    /// <returns>A description of the first failure, or <see langword="null"/>.</returns>
    private static string? CheckDouble(double value, Buffers buffers)
    {
        if (value == 0 || !double.IsFinite(value))
        {
            return null;
        }

        char[] runtime = buffers.Runtime;
        if (!value.TryFormat(runtime, out int runtimeWritten, "R", CultureInfo.InvariantCulture))
        {
            return $"runtime could not format {value}";
        }

        (string expectedDigits, int expectedPoint) = Decompose(runtime.AsSpan(0, runtimeWritten));
        foreach (DoubleField field in new[] { DoubleField.XsdDouble, DoubleField.XsdDecimal })
        {
            string? failure = CheckText(value, field, expectedDigits, expectedPoint, buffers);
            if (failure != null)
            {
                return failure;
            }

            double back = double.Parse(buffers.Text.AsSpan(0, buffers.TextLength), NumberStyles.Float, CultureInfo.InvariantCulture);
            if (BitConverter.DoubleToInt64Bits(back) != BitConverter.DoubleToInt64Bits(value))
            {
                return $"{field} {value:R} ({BitConverter.DoubleToInt64Bits(value):X16}): '{buffers.Text.AsSpan(0, buffers.TextLength)}' parses to {back:R}";
            }
        }

        return null;
    }

    /// <summary>Checks a finite, non-zero float for <see cref="DoubleField.XsdFloat"/> like <see cref="CheckDouble"/>.</summary>
    /// <returns>A description of the first failure, or <see langword="null"/>.</returns>
    private static string? CheckSingle(float value, Buffers buffers)
    {
        if (value == 0 || !float.IsFinite(value))
        {
            return null;
        }

        char[] runtime = buffers.Runtime;
        if (!value.TryFormat(runtime, out int runtimeWritten, "R", CultureInfo.InvariantCulture))
        {
            return $"runtime could not format {value}";
        }

        (string expectedDigits, int expectedPoint) = Decompose(runtime.AsSpan(0, runtimeWritten));
        string? failure = CheckText(value, DoubleField.XsdFloat, expectedDigits, expectedPoint, buffers);
        if (failure != null)
        {
            return failure;
        }

        float back = float.Parse(buffers.Text.AsSpan(0, buffers.TextLength), NumberStyles.Float, CultureInfo.InvariantCulture);
        return BitConverter.SingleToInt32Bits(back) == BitConverter.SingleToInt32Bits(value)
            ? null
            : $"XsdFloat {value:R} ({BitConverter.SingleToInt32Bits(value):X8}): '{buffers.Text.AsSpan(0, buffers.TextLength)}' parses to {back:R}";
    }

    /// <summary>Formats the value into <see cref="Buffers.Text"/> and checks digits and layout.</summary>
    private static string? CheckText(double value, DoubleField field, string expectedDigits, int expectedPoint, Buffers buffers)
    {
        Span<char> text = buffers.Text;
        Span<byte> utf8 = buffers.Utf8;
        if (!InvariantFormat.TryFormat(value, field, text, out int written) || !InvariantFormat.TryFormat(value, field, utf8, out int utf8Written))
        {
            return $"{field} {value:R}: TryFormat returned false";
        }

        buffers.TextLength = written;
        ReadOnlySpan<char> ours = text.Slice(0, written);
        if (utf8Written != written || !Encoding.ASCII.GetString(utf8.Slice(0, utf8Written)).AsSpan().SequenceEqual(ours))
        {
            return $"{field} {value:R}: UTF-8 and UTF-16 differ";
        }

        (string digits, int point) = Decompose(ours);
        if (digits != expectedDigits || point != expectedPoint)
        {
            return $"{field} {value:R}: '{ours}' has digits {digits} x 10^{point}, the runtime {expectedDigits} x 10^{expectedPoint}";
        }

        int decimalExponent = point - 1;
        bool exponentExpected = field != DoubleField.XsdDecimal && (decimalExponent < -7 || decimalExponent > 20);
        int e = ours.IndexOf('E');
        if ((e >= 0) != exponentExpected)
        {
            return $"{field} {value:R}: '{ours}' has the wrong notation";
        }

        ReadOnlySpan<char> mantissa = e >= 0 ? ours.Slice(0, e) : ours;
        if (ours.Contains('+') || (mantissa.Contains('.') && (mantissa[^1] == '0' || mantissa[^1] == '.')))
        {
            return $"{field} {value:R}: '{ours}' has a plus sign, trailing zeros or a trailing point";
        }

        if (e >= 0)
        {
            ReadOnlySpan<char> exponentText = ours.Slice(e + 1);
            if (exponentText.Length > 0 && exponentText[0] == '-')
            {
                exponentText = exponentText.Slice(1);
            }

            if (exponentText.Length == 0 || exponentText[0] == '0')
            {
                return $"{field} {value:R}: '{ours}' has a padded or empty exponent";
            }
        }

        return null;
    }

    /// <summary>
    /// Splits a number text in fixed or exponent notation into its significant digits (no leading or trailing zeros)
    /// and the position of the decimal point p, with value = 0.digits × 10^p.
    /// </summary>
    private static (string Digits, int Point) Decompose(ReadOnlySpan<char> text)
    {
        if (text.Length > 0 && text[0] == '-')
        {
            text = text.Slice(1);
        }

        int exponent = 0;
        int e = text.IndexOfAny('E', 'e');
        if (e >= 0)
        {
            exponent = int.Parse(text.Slice(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            text = text.Slice(0, e);
        }

        StringBuilder digits = new(text.Length);
        int integerDigits = -1;
        foreach (char c in text)
        {
            if (c == '.')
            {
                integerDigits = digits.Length;
            }
            else
            {
                digits.Append(c);
            }
        }

        if (integerDigits < 0)
        {
            integerDigits = digits.Length;
        }

        string all = digits.ToString();
        string trimmed = all.TrimStart('0');
        int leadingZeros = all.Length - trimmed.Length;
        trimmed = trimmed.TrimEnd('0');
        return trimmed.Length == 0 ? ("0", 0) : (trimmed, integerDigits - leadingZeros + exponent);
    }

    private static string Format(double value, DoubleField field)
    {
        char[] chars = new char[InvariantFormat.MaxDoubleFixedLength];
        Assert.IsTrue(InvariantFormat.TryFormat(value, field, chars, out int written));
        return new string(chars, 0, written);
    }

    private static double ParseRuntime(string text)
    {
        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static int CountDigits(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture).Length;
    }

    private static void AddFailure(List<string> failures, string? failure)
    {
        if (failure != null && failures.Count < MaxReportedFailures)
        {
            failures.Add(failure);
        }
    }

    private static void Report(ConcurrentQueue<string> failures, string? failure)
    {
        if (failure != null && failures.Count < MaxReportedFailures)
        {
            failures.Enqueue(failure);
        }
    }

    /// <summary>Reusable buffers of one thread.</summary>
    private sealed class Buffers
    {
        public char[] Runtime { get; } = new char[64];

        public char[] Text { get; } = new char[InvariantFormat.MaxDoubleFixedLength];

        public byte[] Utf8 { get; } = new byte[InvariantFormat.MaxDoubleFixedLength];

        public int TextLength { get; set; }
    }
}
