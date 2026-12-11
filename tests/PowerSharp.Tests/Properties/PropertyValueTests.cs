// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Properties;

/// <summary>
/// Tests of <see cref="PropertyValue"/>: the fifteen kinds, the typed <c>TryGet</c> methods that fail for other kinds, exact
/// round trips of decimals, dates and floating-point bits, retention of raw variant XML, equality by kind and value, and that
/// values do not box (T07.05.02, FR-DOM-184, FR-DOM-185).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-184")]
[Requirement("FR-DOM-185")]
public sealed class PropertyValueTests
{
    private const string RawVector = "<vt:vector xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\" size=\"2\" baseType=\"i4\">\r\n  <vt:i4>1</vt:i4>\t<vt:i4>2</vt:i4>\n</vt:vector>";

    private static readonly DateTimeOffset s_date = new DateTimeOffset(2024, 6, 30, 12, 34, 56, TimeSpan.FromMinutes(330)).AddTicks(1_234_567);

    private static readonly Guid s_guid = new("0f8fad5b-d9cb-469f-a165-70867728950e");

    // One probe per typed read method: the kind it answers for and the call.
    private static readonly (PropertyValueKind Kind, Func<PropertyValue, bool> Probe)[] s_probes =
    [
        (PropertyValueKind.String, static v => v.TryGet(out string? _)),
        (PropertyValueKind.Int32, static v => v.TryGet(out int _)),
        (PropertyValueKind.Int64, static v => v.TryGet(out long _)),
        (PropertyValueKind.UInt32, static v => v.TryGet(out uint _)),
        (PropertyValueKind.UInt64, static v => v.TryGet(out ulong _)),
        (PropertyValueKind.Double, static v => v.TryGet(out double _)),
        (PropertyValueKind.Single, static v => v.TryGet(out float _)),
        (PropertyValueKind.Decimal, static v => v.TryGet(out decimal _)),
        (PropertyValueKind.Currency, static v => v.TryGetCurrency(out decimal _)),
        (PropertyValueKind.Boolean, static v => v.TryGet(out bool _)),
        (PropertyValueKind.DateTime, static v => v.TryGet(out DateTimeOffset _)),
        (PropertyValueKind.Guid, static v => v.TryGet(out Guid _)),
        (PropertyValueKind.Blob, static v => v.TryGet(out ReadOnlyMemory<byte> _)),
        (PropertyValueKind.Error, static v => v.TryGetError(out uint _)),
        (PropertyValueKind.Raw, static v => v.TryGetRaw(out string? _)),
    ];

    // One value of every kind.
    private static PropertyValue[] Samples()
    {
        return
        [
            PropertyValue.From("text"),
            PropertyValue.From(-7),
            PropertyValue.From(-8_000_000_000L),
            PropertyValue.From(7u),
            PropertyValue.From(ulong.MaxValue),
            PropertyValue.From(1.5d),
            PropertyValue.From(2.5f),
            PropertyValue.From(12.50m),
            PropertyValue.FromCurrency(3.1415m),
            PropertyValue.From(true),
            PropertyValue.From(s_date),
            PropertyValue.From(s_guid),
            PropertyValue.From(new byte[] { 1, 2, 3 }),
            PropertyValue.FromError(0x800A0007u),
            PropertyValue.FromRaw(RawVector),
        ];
    }

    // ---- The kinds ----

    [TestMethod]
    public void TheEnumeration_HasExactlyTheFifteenKindsOfTheSpecification()
    {
        PropertyValueKind[] kinds = Enum.GetValues<PropertyValueKind>();

        CollectionAssert.AreEqual(
            new[]
            {
                PropertyValueKind.String, PropertyValueKind.Int32, PropertyValueKind.Int64, PropertyValueKind.UInt32,
                PropertyValueKind.UInt64, PropertyValueKind.Double, PropertyValueKind.Single, PropertyValueKind.Decimal,
                PropertyValueKind.Currency, PropertyValueKind.Boolean, PropertyValueKind.DateTime, PropertyValueKind.Guid,
                PropertyValueKind.Blob, PropertyValueKind.Error, PropertyValueKind.Raw,
            },
            kinds);
        Assert.HasCount(15, kinds);
    }

    [TestMethod]
    public void EverySample_HasItsOwnKind()
    {
        PropertyValue[] samples = Samples();

        CollectionAssert.AreEqual(Enum.GetValues<PropertyValueKind>(), samples.Select(static value => value.Kind).ToArray());
    }

    [TestMethod]
    public void TheDefaultValue_IsTheEmptyString()
    {
        PropertyValue value = default;

        Assert.AreEqual(PropertyValueKind.String, value.Kind);
        Assert.IsTrue(value.TryGet(out string? text));
        Assert.AreEqual(string.Empty, text);
        Assert.AreEqual(PropertyValue.From(string.Empty), value);
        Assert.AreEqual(PropertyValue.From(string.Empty).GetHashCode(), value.GetHashCode());
    }

    // ---- Typed reads fail for other kinds ----

    [TestMethod]
    public void EveryTypedRead_SucceedsOnlyForTheKindItIsFor()
    {
        foreach (PropertyValue sample in Samples())
        {
            foreach ((PropertyValueKind kind, Func<PropertyValue, bool> probe) in s_probes)
            {
                Assert.AreEqual(kind == sample.Kind, probe(sample), $"A {sample.Kind} value, read as {kind}.");
            }
        }
    }

    [TestMethod]
    public void AFailedRead_ReturnsTheDefaultInTheOutParameter()
    {
        var value = PropertyValue.From(42);

        Assert.IsFalse(value.TryGet(out string? text));
        Assert.IsNull(text);
        Assert.IsFalse(value.TryGet(out long wide));
        Assert.AreEqual(0L, wide);
        Assert.IsFalse(value.TryGet(out uint unsigned));
        Assert.AreEqual(0u, unsigned);
        Assert.IsFalse(value.TryGet(out double number));
        Assert.AreEqual(0d, number);
        Assert.IsFalse(value.TryGet(out decimal exact));
        Assert.AreEqual(0m, exact);
        Assert.IsFalse(value.TryGet(out bool flag));
        Assert.IsFalse(flag);
        Assert.IsFalse(value.TryGet(out DateTimeOffset date));
        Assert.AreEqual(default, date);
        Assert.IsFalse(value.TryGet(out Guid guid));
        Assert.AreEqual(Guid.Empty, guid);
        Assert.IsFalse(value.TryGet(out ReadOnlyMemory<byte> bytes));
        Assert.IsTrue(bytes.IsEmpty);
        Assert.IsFalse(value.TryGetRaw(out string? xml));
        Assert.IsNull(xml);
    }

    [TestMethod]
    public void NoKindConvertsToAnother_ANumberIsNotWiderNarrowerSignedOrUnsigned()
    {
        Assert.IsFalse(PropertyValue.From(1).TryGet(out long _));
        Assert.IsFalse(PropertyValue.From(1L).TryGet(out int _));
        Assert.IsFalse(PropertyValue.From(1).TryGet(out uint _));
        Assert.IsFalse(PropertyValue.From(1u).TryGet(out ulong _));
        Assert.IsFalse(PropertyValue.From(1.0f).TryGet(out double _));
        Assert.IsFalse(PropertyValue.From(1.0d).TryGet(out float _));
        Assert.IsFalse(PropertyValue.From(1m).TryGet(out double _));
        Assert.IsFalse(PropertyValue.From(1.0d).TryGet(out decimal _));
        Assert.IsFalse(PropertyValue.FromCurrency(1m).TryGet(out decimal _));
        Assert.IsFalse(PropertyValue.From(1m).TryGetCurrency(out decimal _));
        Assert.IsFalse(PropertyValue.FromError(1u).TryGet(out uint _));
        Assert.IsFalse(PropertyValue.From(1u).TryGetError(out uint _));
        Assert.IsFalse(PropertyValue.From("<a/>").TryGetRaw(out string? _));
        Assert.IsFalse(PropertyValue.FromRaw("<a/>").TryGet(out string? _));
        Assert.IsFalse(PropertyValue.From(1).TryGet(out bool _));
        Assert.IsFalse(PropertyValue.From(true).TryGet(out int _));
    }

    // ---- Round trips ----

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(int.MaxValue)]
    public void Int32_RoundTrips(int number)
    {
        var value = PropertyValue.From(number);

        Assert.AreEqual(PropertyValueKind.Int32, value.Kind);
        Assert.IsTrue(value.TryGet(out int read));
        Assert.AreEqual(number, read);
    }

    [TestMethod]
    [DataRow(long.MinValue)]
    [DataRow(-1L)]
    [DataRow(0L)]
    [DataRow(long.MaxValue)]
    public void Int64_RoundTrips(long number)
    {
        var value = PropertyValue.From(number);

        Assert.AreEqual(PropertyValueKind.Int64, value.Kind);
        Assert.IsTrue(value.TryGet(out long read));
        Assert.AreEqual(number, read);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(1u)]
    [DataRow(uint.MaxValue)]
    public void UInt32_RoundTrips(uint number)
    {
        var value = PropertyValue.From(number);

        Assert.AreEqual(PropertyValueKind.UInt32, value.Kind);
        Assert.IsTrue(value.TryGet(out uint read));
        Assert.AreEqual(number, read);
    }

    [TestMethod]
    [DataRow(0ul)]
    [DataRow(1ul)]
    [DataRow(9_223_372_036_854_775_808ul)]
    [DataRow(ulong.MaxValue)]
    public void UInt64_RoundTrips(ulong number)
    {
        var value = PropertyValue.From(number);

        Assert.AreEqual(PropertyValueKind.UInt64, value.Kind);
        Assert.IsTrue(value.TryGet(out ulong read));
        Assert.AreEqual(number, read);
    }

    [TestMethod]
    public void Double_KeepsEveryBit()
    {
        double[] numbers =
        [
            0d, -0d, 0.1d, -123456.789e100, double.Epsilon, double.MaxValue, double.MinValue,
            double.PositiveInfinity, double.NegativeInfinity, double.NaN, BitConverter.Int64BitsToDouble(0x7FF8_0000_0000_1234),
        ];

        foreach (double number in numbers)
        {
            var value = PropertyValue.From(number);

            Assert.AreEqual(PropertyValueKind.Double, value.Kind);
            Assert.IsTrue(value.TryGet(out double read));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(number), BitConverter.DoubleToInt64Bits(read));
        }
    }

    [TestMethod]
    public void Single_KeepsEveryBit()
    {
        float[] numbers = [0f, -0f, 0.1f, float.Epsilon, float.MaxValue, float.MinValue, float.PositiveInfinity, float.NaN, BitConverter.Int32BitsToSingle(0x7FC0_1234)];

        foreach (float number in numbers)
        {
            var value = PropertyValue.From(number);

            Assert.AreEqual(PropertyValueKind.Single, value.Kind);
            Assert.IsTrue(value.TryGet(out float read));
            Assert.AreEqual(BitConverter.SingleToInt32Bits(number), BitConverter.SingleToInt32Bits(read));
        }
    }

    [TestMethod]
    public void Decimal_KeepsItsScaleAndEveryDigit()
    {
        decimal[] numbers = [0m, 2.50m, 2.5m, 100m, 1.000_000_000_000_000_000_000_000_001m, -79_228_162_514_264_337_593_543_950_335m, decimal.MaxValue, decimal.MinValue, -0.0000000000000000000000000001m];

        foreach (decimal number in numbers)
        {
            var value = PropertyValue.From(number);

            Assert.AreEqual(PropertyValueKind.Decimal, value.Kind);
            Assert.IsTrue(value.TryGet(out decimal read));
            CollectionAssert.AreEqual(decimal.GetBits(number), decimal.GetBits(read), number.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Boolean_RoundTrips()
    {
        Assert.IsTrue(PropertyValue.From(true).TryGet(out bool yes));
        Assert.IsTrue(yes);
        Assert.IsTrue(PropertyValue.From(false).TryGet(out bool no));
        Assert.IsFalse(no);
        Assert.AreEqual(PropertyValueKind.Boolean, PropertyValue.From(false).Kind);
    }

    [TestMethod]
    public void DateTime_KeepsTheTicksAndTheOffsetExactly()
    {
        DateTimeOffset[] dates =
        [
            s_date,
            new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(1, 1, 1, 14, 0, 0, TimeSpan.FromHours(14)),
            DateTimeOffset.MaxValue,
            DateTimeOffset.MinValue,
            new DateTimeOffset(2024, 3, 31, 2, 30, 0, TimeSpan.FromHours(-9.5)),
        ];

        foreach (DateTimeOffset date in dates)
        {
            var value = PropertyValue.From(date);

            Assert.AreEqual(PropertyValueKind.DateTime, value.Kind);
            Assert.IsTrue(value.TryGet(out DateTimeOffset read));
            Assert.AreEqual(date.Ticks, read.Ticks);
            Assert.AreEqual(date.Offset, read.Offset);
            Assert.IsTrue(date.EqualsExact(read));
        }
    }

    [TestMethod]
    public void Guid_RoundTrips()
    {
        foreach (Guid guid in new[] { Guid.Empty, s_guid, new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"), new Guid("00112233-4455-6677-8899-aabbccddeeff") })
        {
            var value = PropertyValue.From(guid);

            Assert.AreEqual(PropertyValueKind.Guid, value.Kind);
            Assert.IsTrue(value.TryGet(out Guid read));
            Assert.AreEqual(guid, read);
        }
    }

    [TestMethod]
    public void String_RoundTripsIncludingEmptyAndNonAscii()
    {
        foreach (string text in new[] { string.Empty, " ", "café \U0001F600\r\n\t", "<a>&amp;</a>" })
        {
            var value = PropertyValue.From(text);

            Assert.AreEqual(PropertyValueKind.String, value.Kind);
            Assert.IsTrue(value.TryGet(out string? read));
            Assert.AreEqual(text, read);
        }
    }

    [TestMethod]
    public void Currency_RoundTripsAmountsOfFourDecimalPlaces()
    {
        decimal[] amounts = [0m, 0.0001m, -0.0001m, 3.1415m, 100m, -922_337_203_685_477.5808m, 922_337_203_685_477.5807m];

        foreach (decimal amount in amounts)
        {
            var value = PropertyValue.FromCurrency(amount);

            Assert.AreEqual(PropertyValueKind.Currency, value.Kind);
            Assert.IsTrue(value.TryGetCurrency(out decimal read));
            Assert.AreEqual(amount, read);
        }
    }

    [TestMethod]
    public void Currency_AcceptsTrailingZerosBeyondTheFourthPlace()
    {
        Assert.IsTrue(PropertyValue.FromCurrency(1.500000m).TryGetCurrency(out decimal read));
        Assert.AreEqual(1.5m, read);
    }

    [TestMethod]
    [DataRow("0.00001")]
    [DataRow("1.23456")]
    [DataRow("922337203685477.5808")]
    [DataRow("-922337203685477.5809")]
    [DataRow("79228162514264337593543950335")]
    public void Currency_RefusesAnAmountThatIsNotAWholeCountOfTenThousandths(string text)
    {
        decimal amount = decimal.Parse(text, CultureInfo.InvariantCulture);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PropertyValue.FromCurrency(amount));
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(0x80020005u)]
    [DataRow(uint.MaxValue)]
    public void Error_RoundTrips(uint code)
    {
        var value = PropertyValue.FromError(code);

        Assert.AreEqual(PropertyValueKind.Error, value.Kind);
        Assert.IsTrue(value.TryGetError(out uint read));
        Assert.AreEqual(code, read);
    }

    // ---- Blobs ----

    [TestMethod]
    public void Blob_CopiesTheBytes_SoLaterChangesToTheSourceDoNotReachTheValue()
    {
        byte[] source = [1, 2, 3, 4];
        var value = PropertyValue.From(source);

        source[0] = 99;

        Assert.IsTrue(value.TryGet(out ReadOnlyMemory<byte> bytes));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, bytes.ToArray());
    }

    [TestMethod]
    public void Blob_CanBeEmpty_AndIsStillABlob()
    {
        var value = PropertyValue.From(ReadOnlyMemory<byte>.Empty);

        Assert.AreEqual(PropertyValueKind.Blob, value.Kind);
        Assert.IsTrue(value.TryGet(out ReadOnlyMemory<byte> bytes));
        Assert.IsTrue(bytes.IsEmpty);
        Assert.AreNotEqual(PropertyValue.From(string.Empty), value);
    }

    [TestMethod]
    public void Blob_ReadsTheSameMemoryEveryTime()
    {
        var value = PropertyValue.From(new byte[] { 5, 6, 7 });

        Assert.IsTrue(value.TryGet(out ReadOnlyMemory<byte> first));
        Assert.IsTrue(value.TryGet(out ReadOnlyMemory<byte> second));
        Assert.IsTrue(first.Span.SequenceEqual(second.Span));
        Assert.IsTrue(first.Equals(second));
    }

    // ---- Raw ----

    [TestMethod]
    public void Raw_KeepsTheVariantXmlCharacterForCharacter()
    {
        var value = PropertyValue.FromRaw(RawVector);

        Assert.AreEqual(PropertyValueKind.Raw, value.Kind);
        Assert.IsTrue(value.TryGetRaw(out string? xml));
        Assert.AreEqual(RawVector, xml);
        Assert.IsFalse(value.TryGet(out string? _));
    }

    [TestMethod]
    public void Raw_DoesNotTrimOrNormalizeWhiteSpaceAroundTheElement()
    {
        const string Padded = "  <vt:empty/>\r\n";

        Assert.IsTrue(PropertyValue.FromRaw(Padded).TryGetRaw(out string? xml));
        Assert.AreEqual(Padded, xml);
    }

    [TestMethod]
    public void Raw_SurvivesACloneOfTheValueAsAStructCopy()
    {
        var value = PropertyValue.FromRaw("<vt:null/>");
        PropertyValue copy = value;

        Assert.IsTrue(copy.TryGetRaw(out string? xml));
        Assert.AreEqual("<vt:null/>", xml);
        Assert.AreEqual(value, copy);
    }

    // ---- Arguments ----

    [TestMethod]
    public void NullAndEmptyArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PropertyValue.From((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PropertyValue.FromRaw(null!));
        Assert.ThrowsExactly<ArgumentException>(() => PropertyValue.FromRaw(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => PropertyValue.FromRaw(" \r\n\t"));
    }

    // ---- Equality ----

    [TestMethod]
    public void EqualValues_AreEqualAndHashAlike()
    {
        PropertyValue[] first = Samples();
        PropertyValue[] second = Samples();

        for (int i = 0; i < first.Length; i++)
        {
            Assert.AreEqual(first[i], second[i], first[i].Kind.ToString());
            Assert.IsTrue(first[i] == second[i]);
            Assert.IsFalse(first[i] != second[i]);
            Assert.AreEqual(first[i].GetHashCode(), second[i].GetHashCode(), first[i].Kind.ToString());
            Assert.IsTrue(first[i].Equals((object)second[i]));
        }
    }

    [TestMethod]
    public void ValuesOfDifferentKinds_AreNeverEqual_EvenWhenTheNumbersAre()
    {
        PropertyValue[] numbers =
        [
            PropertyValue.From(1), PropertyValue.From(1L), PropertyValue.From(1u), PropertyValue.From(1ul),
            PropertyValue.From(1d), PropertyValue.From(1f), PropertyValue.From(1m), PropertyValue.FromCurrency(0.0001m),
            PropertyValue.From(true), PropertyValue.FromError(1u),
        ];

        for (int i = 0; i < numbers.Length; i++)
        {
            for (int j = 0; j < numbers.Length; j++)
            {
                Assert.AreEqual(i == j, numbers[i] == numbers[j], $"{numbers[i].Kind} and {numbers[j].Kind}");
            }
        }

        Assert.AreNotEqual(PropertyValue.From("<a/>"), PropertyValue.FromRaw("<a/>"));
        Assert.AreNotEqual(PropertyValue.From(string.Empty), PropertyValue.From(false));
    }

    [TestMethod]
    public void ValuesOfTheSameKindWithDifferentValues_AreNotEqual()
    {
        Assert.AreNotEqual(PropertyValue.From(1), PropertyValue.From(2));
        Assert.AreNotEqual(PropertyValue.From("a"), PropertyValue.From("A"));
        Assert.AreNotEqual(PropertyValue.From(true), PropertyValue.From(false));
        Assert.AreNotEqual(PropertyValue.From(s_guid), PropertyValue.From(Guid.Empty));
        Assert.AreNotEqual(PropertyValue.From(new byte[] { 1, 2 }), PropertyValue.From(new byte[] { 1, 3 }));
        Assert.AreNotEqual(PropertyValue.From(new byte[] { 1, 2 }), PropertyValue.From(new byte[] { 1, 2, 0 }));
        Assert.AreNotEqual(PropertyValue.From(1.5d), PropertyValue.From(1.6d));
        Assert.AreNotEqual(PropertyValue.FromRaw("<a/>"), PropertyValue.FromRaw("<a />"));
    }

    [TestMethod]
    public void FloatingPointDecimalAndDateEquality_IsByValue()
    {
        Assert.AreEqual(PropertyValue.From(0d), PropertyValue.From(-0d));
        Assert.AreEqual(PropertyValue.From(0d).GetHashCode(), PropertyValue.From(-0d).GetHashCode());
        Assert.AreEqual(PropertyValue.From(double.NaN), PropertyValue.From(double.NaN));
        Assert.AreEqual(PropertyValue.From(float.NaN), PropertyValue.From(float.NaN));
        Assert.AreEqual(PropertyValue.From(2.5m), PropertyValue.From(2.50m));
        Assert.AreEqual(PropertyValue.From(2.5m).GetHashCode(), PropertyValue.From(2.50m).GetHashCode());

        DateTimeOffset utc = new(2024, 6, 30, 7, 4, 56, TimeSpan.Zero);
        DateTimeOffset local = utc.ToOffset(TimeSpan.FromHours(5.5));
        Assert.AreEqual(PropertyValue.From(utc), PropertyValue.From(local));
        Assert.AreEqual(PropertyValue.From(utc).GetHashCode(), PropertyValue.From(local).GetHashCode());
        Assert.AreNotEqual(PropertyValue.From(utc), PropertyValue.From(utc.AddTicks(1)));
    }

    [TestMethod]
    public void Values_WorkAsKeysOfHashedCollections()
    {
        var set = new HashSet<PropertyValue>(Samples());

        Assert.HasCount(15, set);
        foreach (PropertyValue sample in Samples())
        {
            Assert.Contains(sample, set);
        }

        Assert.DoesNotContain(PropertyValue.From(-8), set);
    }

    // ---- Text and allocation ----

    [TestMethod]
    public void ToString_NamesTheKindAndNeverDependsOnTheCurrentCulture()
    {
        // The tests run in invariant globalization mode, so a hostile culture is built from the invariant one.
        CultureInfo saved = CultureInfo.CurrentCulture;
        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.NumberFormat.NumberDecimalSeparator = ",";
        hostile.NumberFormat.NegativeSign = "~";
        hostile.DateTimeFormat.DateSeparator = "#";
        try
        {
            CultureInfo.CurrentCulture = hostile;

            Assert.AreEqual("Double: 1.5", PropertyValue.From(1.5d).ToString());
            Assert.AreEqual("Single: 2.5", PropertyValue.From(2.5f).ToString());
            Assert.AreEqual("Decimal: 12.50", PropertyValue.From(12.50m).ToString());
            Assert.AreEqual("Currency: 3.1415", PropertyValue.FromCurrency(3.1415m).ToString());
            Assert.AreEqual("Int32: -7", PropertyValue.From(-7).ToString());
            Assert.AreEqual("Int64: -8000000000", PropertyValue.From(-8_000_000_000L).ToString());
            Assert.AreEqual("UInt64: 18446744073709551615", PropertyValue.From(ulong.MaxValue).ToString());
            Assert.AreEqual("Boolean: true", PropertyValue.From(true).ToString());
            Assert.AreEqual("DateTime: 2024-06-30T12:34:56.1234567+05:30", PropertyValue.From(s_date).ToString());
            Assert.AreEqual("Guid: 0f8fad5b-d9cb-469f-a165-70867728950e", PropertyValue.From(s_guid).ToString());
            Assert.AreEqual("Blob: 3 bytes", PropertyValue.From(new byte[] { 1, 2, 3 }).ToString());
            Assert.AreEqual("Error: 0x800A0007", PropertyValue.FromError(0x800A0007u).ToString());
            Assert.AreEqual("String: text", PropertyValue.From("text").ToString());
            Assert.AreEqual("Raw: <vt:null/>", PropertyValue.FromRaw("<vt:null/>").ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void NumbersBooleansDatesGuidsAndDecimals_AreCreatedReadAndComparedWithoutAllocating()
    {
        DateTimeOffset date = s_date;
        Guid guid = s_guid;
        var sink = default(PropertyValue);
        long checksum = 0;

        // Warm up so that the first-call costs of the JIT are not counted.
        for (int i = 0; i < 4; i++)
        {
            checksum += Exercise(i, date, guid, ref sink);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            checksum += Exercise(i, date, guid, ref sink);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated, "Creating, reading and comparing values must not box or allocate.");
        Assert.AreNotEqual(0L, checksum);
    }

    private static long Exercise(int i, DateTimeOffset date, Guid guid, ref PropertyValue sink)
    {
        long sum = 0;
        var a = PropertyValue.From(i);
        var b = PropertyValue.From((long)i);
        var c = PropertyValue.From((double)i);
        var d = PropertyValue.From((decimal)i);
        var e = PropertyValue.From(date);
        var f = PropertyValue.From(guid);
        var g = PropertyValue.From(i % 2 == 0);
        var h = PropertyValue.FromCurrency(i);
        sum += a.TryGet(out int ai) ? ai + 1 : 0;
        sum += b.TryGet(out long bi) ? bi + 1 : 0;
        sum += c.TryGet(out double ci) ? (long)ci + 1 : 0;
        sum += d.TryGet(out decimal di) ? (long)di + 1 : 0;
        sum += e.TryGet(out DateTimeOffset ei) ? ei.Ticks & 7 : 0;
        sum += f.TryGet(out Guid fi) ? fi.GetHashCode() & 7 : 0;
        sum += g.TryGet(out bool gi) && gi ? 1 : 0;
        sum += h.TryGetCurrency(out decimal hi) ? (long)hi + 1 : 0;
        sum += a == b ? 1 : 0;
        sum += c.Equals(d) ? 1 : 0;
        sum += e.GetHashCode() & 1;
        sink = a;
        return sum;
    }
}
