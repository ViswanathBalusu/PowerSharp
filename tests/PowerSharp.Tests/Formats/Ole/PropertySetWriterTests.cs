// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats.Ole;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ole;

/// <summary>
/// Tests of <see cref="PropertySetWriter"/> (T22.18.04, FR-PPT-336, SR-PPT-010): the exact bytes of a stream laid out by hand, byte equality
/// with the independent <see cref="PropertySetBuilder"/> of the tests, a round trip of every value kind through <see cref="PropertySetReader"/>,
/// the dictionary padding of Unicode sections, code page 932 and 1200 strings, raw properties, the choice of the code page, the limits and
/// the errors of a stream that cannot be described. The expected bytes are literals or come from the independent builder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-336")]
[Requirement("SR-PPT-010")]
public sealed class PropertySetWriterTests
{
    private const string PartName = "\u0005SummaryInformation";
    private const uint SystemIdentifier = 0x0002_0006;

    private static readonly Guid s_format = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    private static readonly byte[] s_japanese = [0x93, 0xFA, 0x96, 0x7B, 0x8C, 0xEA];

    private static DiagnosticsReporter NewReporter()
    {
        return new DiagnosticsReporter(new CollectingDiagnosticsSink());
    }

    private static OlePropertySection NewSection(int? codePage, IReadOnlyDictionary<uint, string>? dictionary = null)
    {
        return new OlePropertySection(s_format, 0, codePage ?? 1252, codePage is not null, dictionary);
    }

    private static OleProperty P(uint id, OleValue value)
    {
        return new OleProperty(id, 0, value, default);
    }

    private static byte[] Write(OlePropertySection section, int maxProperties = 10_000, long maxBytes = PropertySetWriter.DefaultMaxBytes)
    {
        return Write([section], maxProperties, maxBytes);
    }

    private static byte[] Write(OlePropertySection[] sections, int maxProperties = 10_000, long maxBytes = PropertySetWriter.DefaultMaxBytes)
    {
        var stream = new OlePropertySetStream(0, SystemIdentifier, Guid.Empty, sections);
        return PropertySetWriter.Write(stream, NewReporter(), PartName, maxProperties, maxBytes);
    }

    private static OlePropertySetStream ReadBack(byte[] data, CollectingDiagnosticsSink? sink = null)
    {
        sink ??= new CollectingDiagnosticsSink();
        OlePropertySetStream? stream = PropertySetReader.Read(data, PartName, new DiagnosticsReporter(sink), 10_000);
        Assert.IsNotNull(stream);
        Assert.AreEqual(0, sink.Diagnostics.Count);
        return stream;
    }

    private static OleValue Value(OlePropertySetStream stream, uint id, int section = 0)
    {
        Assert.IsTrue(stream.Sections[section].TryGetProperty(id, out OleProperty property), "property " + id);
        Assert.IsNotNull(property.Value, "property " + id);
        return property.Value;
    }

    // ---- The bytes ----

    [TestMethod]
    public void Write_ProducesTheBytesOfALayoutDoneByHand()
    {
        OlePropertySection section = NewSection(1252);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "Hi")));

        byte[] written = Write(section);

        byte[] expected =
        [
            // Header: byte order, version 0, system identifier 0x00020006, zero CLSID, one section.
            0xFE, 0xFF, 0x00, 0x00, 0x06, 0x00, 0x02, 0x00,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0x01, 0x00, 0x00, 0x00,

            // The section entry: the format identifier and the offset 48.
            0xE0, 0x85, 0x9F, 0xF2, 0xF9, 0x4F, 0x68, 0x10, 0xAB, 0x91, 0x08, 0x00, 0x2B, 0x27, 0xB3, 0xD9,
            0x30, 0x00, 0x00, 0x00,

            // The section: size 44, two properties, the table (identifier 1 at 24, identifier 2 at 32).
            0x2C, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x00, 0x00, 0x18, 0x00, 0x00, 0x00,
            0x02, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00,

            // CodePage: VT_I2, padding, 1252 = 0x04E4, padding.
            0x02, 0x00, 0x00, 0x00, 0xE4, 0x04, 0x00, 0x00,

            // VT_LPSTR "Hi": padding, size 3 with the terminator, the characters, padding to 4.
            0x1E, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x48, 0x69, 0x00, 0x00,
        ];
        CollectionAssert.AreEqual(expected, written);
    }

    [TestMethod]
    public void Write_MatchesTheIndependentBuilder_ForEveryScalarType()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 1252)
            .Add(2, Typed.LpStr("Quarterly plan"))
            .Add(3, Typed.I4(-5))
            .Add(4, Typed.UI4(0xFFFF_FFFE))
            .Add(5, Typed.R8(1.5))
            .Add(6, Typed.Bool(true))
            .Add(7, Typed.Bool(false))
            .Add(8, Typed.FileTime(133_485_408_000_000_000L))
            .Add(9, Typed.LpWStr("Ünï 日本"))
            .Add(10, Typed.Blob([1, 2, 3]))
            .Add(11, Typed.I2(-2));
        OlePropertySection section = NewSection(1252);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "Quarterly plan")));
        section.Add(P(3, OleValue.ForInteger(OleVarType.I4, -5)));
        section.Add(P(4, OleValue.ForInteger(OleVarType.UI4, 0xFFFF_FFFEL)));
        section.Add(P(5, OleValue.ForReal(OleVarType.R8, 1.5)));
        section.Add(P(6, OleValue.ForBoolean(true)));
        section.Add(P(7, OleValue.ForBoolean(false)));
        section.Add(P(8, OleValue.ForFileTime(133_485_408_000_000_000L)));
        section.Add(P(9, OleValue.ForText(OleVarType.LpWStr, "Ünï 日本")));
        section.Add(P(10, OleValue.ForBytes(OleVarType.Blob, [1, 2, 3])));
        section.Add(P(11, OleValue.ForInteger(OleVarType.I2, -2)));

        CollectionAssert.AreEqual(builder.ToArray(), Write(section));
    }

    [TestMethod]
    public void Write_MatchesTheIndependentBuilder_ForCodePage1200Strings()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 1200).Add(2, Typed.LpStr("Привет 日本", 1200));
        OlePropertySection section = NewSection(1200);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "Привет 日本")));

        byte[] written = Write(section);

        CollectionAssert.AreEqual(builder.ToArray(), written);

        // The size of the LPSTR counts bytes, terminator included, and is even: 9 characters and a terminator are 20 bytes.
        OlePropertySetStream stream = ReadBack(written);
        Assert.AreEqual("Привет 日本", Value(stream, 2).Text);
        Assert.IsTrue(stream.Sections[0].TryGetProperty(2, out OleProperty property));
        Assert.AreEqual(20u, BinaryPrimitives.ReadUInt32LittleEndian(property.Raw.Span[4..]));
    }

    [TestMethod]
    public void Write_EncodesJapaneseTextWithCodePage932()
    {
        // The Shift JIS bytes are literals, not produced by an encoder.
        OlePropertySection section = NewSection(932);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "日本語")));

        OlePropertySetStream stream = ReadBack(Write(section));

        Assert.IsTrue(stream.Sections[0].TryGetProperty(2, out OleProperty property));
        byte[] expected = [0x1E, 0, 0, 0, 7, 0, 0, 0, .. s_japanese, 0x00, 0x00];
        CollectionAssert.AreEqual(expected, property.Raw.ToArray());
        Assert.AreEqual("日本語", property.Value!.Text);
        Assert.AreEqual(932, stream.Sections[0].CodePage);
    }

    [TestMethod]
    public void Write_WritesTheCodePageAsAnUnsignedSixteenBitPattern()
    {
        OlePropertySection section = NewSection(65001);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "é")));

        OlePropertySetStream stream = ReadBack(Write(section));

        Assert.AreEqual(65001, stream.Sections[0].CodePage);
        Assert.IsTrue(stream.Sections[0].TryGetProperty(2, out OleProperty property));
        CollectionAssert.AreEqual(new byte[] { 0x1E, 0, 0, 0, 3, 0, 0, 0, 0xC3, 0xA9, 0x00, 0x00 }, property.Raw.ToArray());
    }

    [TestMethod]
    public void Write_AWriteWithoutACodePageWritesNoCodePageProperty()
    {
        OlePropertySection section = NewSection(null);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "é")));

        OlePropertySetStream stream = ReadBack(Write(section));

        Assert.IsFalse(stream.Sections[0].HasCodePage);
        Assert.AreEqual("é", Value(stream, 2).Text);
        Assert.IsTrue(stream.Sections[0].TryGetProperty(2, out OleProperty property));
        CollectionAssert.AreEqual(new byte[] { 0x1E, 0, 0, 0, 2, 0, 0, 0, 0xE9, 0x00, 0x00, 0x00 }, property.Raw.ToArray());
    }

    [TestMethod]
    public void Write_TheTextEndsAtItsFirstNul()
    {
        OlePropertySection section = NewSection(1252);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "abc\0def")));
        section.Add(P(3, OleValue.ForText(OleVarType.LpWStr, "xy\0z")));

        OlePropertySetStream stream = ReadBack(Write(section));

        Assert.AreEqual("abc", Value(stream, 2).Text);
        Assert.AreEqual("xy", Value(stream, 3).Text);
    }

    [TestMethod]
    public void Write_ACharacterTheCodePageCannotHoldBecomesAQuestionMark()
    {
        OlePropertySection section = NewSection(1252);
        section.Add(P(2, OleValue.ForText(OleVarType.LpStr, "a日b")));

        OlePropertySetStream stream = ReadBack(Write(section));

        Assert.AreEqual("a?b", Value(stream, 2).Text);
    }

    // ---- The dictionary ----

    [TestMethod]
    public void Write_MatchesTheIndependentBuilder_ForADictionaryInAnAnsiSection()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 1252)
            .Dictionary((2, "Alpha"), (3, "Zoë"))
            .Add(2, Typed.I4(1))
            .Add(3, Typed.LpStr("x"));
        var names = new Dictionary<uint, string> { [3] = "Zoë", [2] = "Alpha" };
        OlePropertySection section = NewSection(1252, names);
        section.Add(P(2, OleValue.ForInteger(OleVarType.I4, 1)));
        section.Add(P(3, OleValue.ForText(OleVarType.LpStr, "x")));

        byte[] written = Write(section);

        CollectionAssert.AreEqual(builder.ToArray(), written);
        OlePropertySetStream stream = ReadBack(written);
        Assert.AreEqual("Alpha", stream.Sections[0].Dictionary![2]);
        Assert.AreEqual("Zoë", stream.Sections[0].Dictionary![3]);
    }

    [TestMethod]
    public void Write_PadsDictionaryNamesOfAUnicodeSectionOnly()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 1200)
            .Dictionary((2, "AB"), (3, "Привет"))
            .Add(2, Typed.I4(1))
            .Add(3, Typed.I4(2));
        var names = new Dictionary<uint, string> { [2] = "AB", [3] = "Привет" };
        OlePropertySection section = NewSection(1200, names);
        section.Add(P(2, OleValue.ForInteger(OleVarType.I4, 1)));
        section.Add(P(3, OleValue.ForInteger(OleVarType.I4, 2)));

        byte[] written = Write(section);

        CollectionAssert.AreEqual(builder.ToArray(), written);
        OlePropertySetStream stream = ReadBack(written);
        Assert.AreEqual("AB", stream.Sections[0].Dictionary![2]);
        Assert.AreEqual("Привет", stream.Sections[0].Dictionary![3]);
        Assert.AreEqual(2, Value(stream, 3).Integer);
    }

    [TestMethod]
    public void Write_DoesNotPadDictionaryNamesOfAnAnsiSection()
    {
        // "ab" is 3 bytes with its terminator: the entry is 4 + 4 + 3 bytes, and the next entry starts right after it.
        var names = new Dictionary<uint, string> { [2] = "ab", [3] = "c" };
        OlePropertySection section = NewSection(1252, names);

        byte[] written = Write(section);

        OlePropertySetStream stream = ReadBack(written);
        Assert.IsTrue(stream.Sections[0].Dictionary is { Count: 2 });
        byte[] expectedDictionary =
        [
            2, 0, 0, 0,
            2, 0, 0, 0, 3, 0, 0, 0, 0x61, 0x62, 0x00,
            3, 0, 0, 0, 2, 0, 0, 0, 0x63, 0x00,
        ];

        // The dictionary is the first value of the section, after the 8-byte header and two table entries of 8 bytes.
        int sectionOffset = 28 + 20;
        int dictionary = sectionOffset + 8 + 16;
        CollectionAssert.AreEqual(expectedDictionary, written.AsSpan(dictionary, expectedDictionary.Length).ToArray());
    }

    // ---- Every kind of value ----

    [TestMethod]
    public void Write_RoundTripsEveryKindOfValueThroughTheReader()
    {
        byte[] decimalBytes = [0, 0, 2, 0x80, 0, 0, 0, 0, 0x39, 0x30, 0, 0, 0, 0, 0, 0];
        var elementsOfVariants = new List<OleValue>
        {
            OleValue.ForText(OleVarType.LpStr, "Slide Titles"),
            OleValue.ForInteger(OleVarType.I4, 12),
            OleValue.ForText(OleVarType.LpWStr, "Hidden"),
            OleValue.ForInteger(OleVarType.I4, 0),
        };
        OleValue[] values =
        [
            OleValue.ForEmpty(OleVarType.Empty),
            OleValue.ForEmpty(OleVarType.Null),
            OleValue.ForInteger(OleVarType.I1, -3),
            OleValue.ForInteger(OleVarType.UI1, 200),
            OleValue.ForInteger(OleVarType.I2, -2),
            OleValue.ForInteger(OleVarType.UI2, 65_000),
            OleValue.ForInteger(OleVarType.I4, int.MinValue),
            OleValue.ForInteger(OleVarType.UI4, 4_000_000_000L),
            OleValue.ForInteger(OleVarType.I8, long.MinValue),
            OleValue.ForInteger(OleVarType.UI8, -1),
            OleValue.ForInteger(OleVarType.Int, -7),
            OleValue.ForInteger(OleVarType.UInt, 7),
            OleValue.ForInteger(OleVarType.Error, 0x8000_4005L),
            OleValue.ForInteger(OleVarType.HResult, 0x8000_4005L),
            OleValue.ForInteger(OleVarType.Cy, 12_345),
            OleValue.ForReal(OleVarType.R4, 1.25),
            OleValue.ForReal(OleVarType.R8, -2.5e10),
            OleValue.ForReal(OleVarType.Date, 44_000.5),
            OleValue.ForBoolean(true),
            OleValue.ForBoolean(false),
            OleValue.ForFileTime(133_485_408_000_000_000L),
            OleValue.ForBytes(OleVarType.DecimalNumber, decimalBytes),
            OleValue.ForClassId(new Guid("00112233-4455-6677-8899-AABBCCDDEEFF")),
            OleValue.ForText(OleVarType.Bstr, "bstr"),
            OleValue.ForText(OleVarType.LpStr, "lpstr"),
            OleValue.ForText(OleVarType.LpWStr, "lpwstr 日本"),
            OleValue.ForBytes(OleVarType.Blob, [1, 2, 3, 4, 5]),
            OleValue.ForBytes(OleVarType.BlobObject, []),
            OleValue.ForBytes(OleVarType.ClipboardFormat, [0xFF, 0xFF, 0xFF, 0xFF, 8, 0, 0, 0, 9, 9]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.I4, [OleValue.ForInteger(OleVarType.I4, 1), OleValue.ForInteger(OleVarType.I4, -2), OleValue.ForInteger(OleVarType.I4, 3)]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.UI1, [OleValue.ForInteger(OleVarType.UI1, 1), OleValue.ForInteger(OleVarType.UI1, 2), OleValue.ForInteger(OleVarType.UI1, 3)]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.R8, [OleValue.ForReal(OleVarType.R8, 0.5), OleValue.ForReal(OleVarType.R8, 1.5)]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.Bool, [OleValue.ForBoolean(true), OleValue.ForBoolean(false), OleValue.ForBoolean(true)]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.FileTime, [OleValue.ForFileTime(1), OleValue.ForFileTime(2)]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.ClassId, [OleValue.ForClassId(Guid.Empty)]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.LpStr, [OleValue.ForText(OleVarType.LpStr, "a"), OleValue.ForText(OleVarType.LpStr, "bcd")]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.LpWStr, [OleValue.ForText(OleVarType.LpWStr, "日"), OleValue.ForText(OleVarType.LpWStr, "xyz")]),
            OleValue.ForVector(OleVarType.Vector | OleVarType.Variant, elementsOfVariants),
            OleValue.ForVector(OleVarType.Vector | OleVarType.I4, []),
        ];
        OlePropertySection section = NewSection(1252);
        for (int i = 0; i < values.Length; i++)
        {
            section.Add(P((uint)(2 + i), values[i]));
        }

        byte[] written = Write(section);

        OlePropertySetStream stream = ReadBack(written);
        Assert.AreEqual(values.Length, stream.Sections[0].Properties.Count);
        for (int i = 0; i < values.Length; i++)
        {
            AssertSame(values[i], Value(stream, (uint)(2 + i)), "value " + i);
        }

        // Writing what was read gives the same bytes.
        CollectionAssert.AreEqual(written, Write(stream.Sections[0]));
    }

    [TestMethod]
    public void Write_AlignsEveryValueToFourBytes()
    {
        OlePropertySection section = NewSection(1252);
        section.Add(P(2, OleValue.ForInteger(OleVarType.I1, 1)));
        section.Add(P(3, OleValue.ForInteger(OleVarType.UI2, 2)));
        section.Add(P(4, OleValue.ForVector(OleVarType.Vector | OleVarType.UI1, [OleValue.ForInteger(OleVarType.UI1, 1)])));
        section.Add(P(5, OleValue.ForText(OleVarType.LpStr, "abcd")));
        section.Add(P(6, OleValue.ForInteger(OleVarType.I4, 9)));

        byte[] written = Write(section);

        Assert.AreEqual(0, written.Length % 4);
        OlePropertySetStream stream = ReadBack(written);
        foreach (OleProperty property in stream.Sections[0].Properties)
        {
            Assert.AreEqual(0L, property.Offset % 4, "property " + property.Id);
        }

        Assert.AreEqual(9, Value(stream, 6).Integer);
        Assert.AreEqual("abcd", Value(stream, 5).Text);
    }

    // ---- Reading what was read ----

    [TestMethod]
    public void Write_WritesAStreamTheReaderReadBackToTheSameBytes()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 932)
            .Dictionary((2, "Name"), (3, "Other"))
            .Add(2, Typed.LpStr("日本", 932))
            .Add(3, Typed.I4(7))
            .Add(4, Typed.VectorLpStr(["a", "bc"], 932))
            .Add(5, Typed.FileTime(133_485_408_000_000_000L))
            .Add(6, Typed.Raw(0x2003, 1, 2, 3, 4, 5, 6, 7, 8))
            .Add(7, Typed.Blob([9, 8, 7]));
        byte[] original = builder.ToArray();

        OlePropertySetStream stream = ReadBack(original);
        byte[] rewritten = PropertySetWriter.Write(stream, NewReporter(), PartName);

        CollectionAssert.AreEqual(original, rewritten);
        Assert.IsNull(stream.Sections[0].Properties.Single(static p => p.Id == 6).Value);
    }

    [TestMethod]
    public void Write_CopiesTheRawBytesOfAPropertyTheReaderDoesNotInterpret()
    {
        // A VT_ARRAY | VT_I4 property is not interpreted; its bytes are written as they are, and padded.
        OlePropertySection section = NewSection(1252);
        byte[] raw = [0x03, 0x20, 0x00, 0x00, 1, 2, 3, 4, 5];
        section.Add(new OleProperty(2, 0, null, raw));
        section.Add(P(3, OleValue.ForInteger(OleVarType.I4, 5)));

        byte[] written = Write(section);

        OlePropertySetStream stream = ReadBack(written);
        Assert.IsTrue(stream.Sections[0].TryGetProperty(2, out OleProperty property));
        Assert.IsNull(property.Value);
        CollectionAssert.AreEqual(new byte[] { 0x03, 0x20, 0x00, 0x00, 1, 2, 3, 4, 5, 0, 0, 0 }, property.Raw.ToArray());
        Assert.AreEqual(5, Value(stream, 3).Integer);
    }

    [TestMethod]
    public void Write_ASectionIsWrittenInAscendingOrderOfIdentifierWhateverTheOrderGiven()
    {
        OlePropertySection ordered = NewSection(1252);
        ordered.Add(P(2, OleValue.ForInteger(OleVarType.I4, 2)));
        ordered.Add(P(9, OleValue.ForInteger(OleVarType.I4, 9)));
        ordered.Add(P(5, OleValue.ForInteger(OleVarType.I4, 5)));
        OlePropertySection other = NewSection(1252);
        other.Add(P(5, OleValue.ForInteger(OleVarType.I4, 5)));
        other.Add(P(9, OleValue.ForInteger(OleVarType.I4, 9)));
        other.Add(P(2, OleValue.ForInteger(OleVarType.I4, 2)));

        CollectionAssert.AreEqual(Write(ordered), Write(other));
        CollectionAssert.AreEqual(Write(ordered), Write(ordered));
    }

    [TestMethod]
    public void Write_WritesTwoSectionsAtTheirOffsets()
    {
        var second = new OlePropertySection(new Guid("D5CDD505-2E9C-101B-9397-08002B2CF9AE"), 0, 1252, true, new Dictionary<uint, string> { [2] = "Custom" });
        second.Add(P(2, OleValue.ForText(OleVarType.LpStr, "value")));
        OlePropertySection first = NewSection(1252);
        first.Add(P(2, OleValue.ForText(OleVarType.LpStr, "first")));

        OlePropertySetStream stream = ReadBack(Write([first, second]));

        Assert.AreEqual(2, stream.Sections.Count);
        Assert.AreEqual("first", Value(stream, 2).Text);
        Assert.AreEqual("value", Value(stream, 2, 1).Text);
        Assert.AreEqual("Custom", stream.Sections[1].Dictionary![2]);
        Assert.AreEqual(s_format, stream.Sections[0].FormatId);
    }

    [TestMethod]
    public void Write_WritesTheHeaderFields()
    {
        var classId = new Guid("11223344-5566-7788-99AA-BBCCDDEEFF00");
        var stream = new OlePropertySetStream(1, 0x0003_0105, classId, [NewSection(1252)]);

        byte[] written = PropertySetWriter.Write(stream, NewReporter(), PartName);

        OlePropertySetStream read = ReadBack(written);
        Assert.AreEqual(1, read.Version);
        Assert.AreEqual(0x0003_0105u, read.SystemIdentifier);
        Assert.AreEqual(classId, read.ClassId);
    }

    // ---- FILETIME (SR-PPT-010) ----

    [TestMethod]
    public void ToFileTime_IsTheUtcInstantWhateverTheOffset()
    {
        // 2024-01-02 09:00 at +09:00 is 2024-01-02 00:00 UTC: 133,485,408,000,000,000 plus one day of 864,000,000,000 ticks.
        var local = new DateTimeOffset(2024, 1, 2, 9, 0, 0, TimeSpan.FromHours(9));
        var utc = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.AreEqual(133_486_272_000_000_000L, OleValue.ToFileTime(local));
        Assert.AreEqual(133_486_272_000_000_000L, OleValue.ToFileTime(utc));
    }

    // ---- The code page ----

    [TestMethod]
    public void SelectCodePage_KeepsTheSourceCodePageWhenEveryTextFitsIt()
    {
        Assert.AreEqual(1252, PropertySetWriter.SelectCodePage(1252, ["Café", "Zoë", ""]));
        Assert.AreEqual(932, PropertySetWriter.SelectCodePage(932, ["日本語", "abc"]));
        Assert.AreEqual(65001, PropertySetWriter.SelectCodePage(65001, ["日本語", "Привет"]));
        Assert.AreEqual(1200, PropertySetWriter.SelectCodePage(1200, ["日本語"]));
    }

    [TestMethod]
    public void SelectCodePage_SwitchesTo1200WhenATextDoesNotFit()
    {
        Assert.AreEqual(1200, PropertySetWriter.SelectCodePage(1252, ["Plain", "日本語"]));
        Assert.AreEqual(1200, PropertySetWriter.SelectCodePage(932, ["مرحبا"]));
        Assert.AreEqual(1200, PropertySetWriter.SelectCodePage(20127, ["é"]));
    }

    [TestMethod]
    public void SelectCodePage_Uses1200ForACodePageWithoutAnEncoding()
    {
        Assert.AreEqual(1200, PropertySetWriter.SelectCodePage(31_337, ["abc"]));
        Assert.AreEqual(1200, PropertySetWriter.SelectCodePage(-1, ["abc"]));
        Assert.AreEqual(1200, PropertySetWriter.SelectCodePage(70_000, ["abc"]));
    }

    [TestMethod]
    public void CanRepresent_ChecksTheTextExactly()
    {
        Assert.IsTrue(PropertySetWriter.CanRepresent(1252, "€"));
        Assert.IsFalse(PropertySetWriter.CanRepresent(28_591, "€"));
        Assert.IsFalse(PropertySetWriter.CanRepresent(1252, "\u0152\u4E2D"));
        Assert.IsTrue(PropertySetWriter.CanRepresent(1200, "\u4E2D\uD83D\uDE00"));
    }

    // ---- Limits and errors ----

    [TestMethod]
    public void Write_StopsWithAResourceLimitWhenASectionHasTooManyProperties()
    {
        OlePropertySection section = NewSection(1252);
        for (uint id = 2; id < 12; id++)
        {
            section.Add(P(id, OleValue.ForInteger(OleVarType.I4, 1)));
        }

        // The code page is a property too: 1 + 10 properties.
        _ = Write(section, maxProperties: 11);
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Write(section, maxProperties: 10));
        Assert.AreEqual(PptLimits.PropertiesPerPropertySetId, exception.LimitId);
    }

    [TestMethod]
    public void Write_StopsWithAResourceLimitWhenAVectorHasTooManyElements()
    {
        var elements = new List<OleValue>();
        for (int i = 0; i < 20; i++)
        {
            elements.Add(OleValue.ForInteger(OleVarType.I4, i));
        }

        OlePropertySection section = NewSection(1252);
        section.Add(P(2, OleValue.ForVector(OleVarType.Vector | OleVarType.I4, elements)));

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Write(section, maxProperties: 19));
        _ = Write(section, maxProperties: 20);
    }

    [TestMethod]
    public void Write_StopsWithAResourceLimitWhenTheStreamIsTooLarge()
    {
        OlePropertySection section = NewSection(1252);
        section.Add(P(2, OleValue.ForBytes(OleVarType.Blob, new byte[10_000])));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Write(section, maxBytes: 5_000));
        Assert.AreEqual(new LimitId("MaxPropertySetBytes"), exception.LimitId);
        _ = Write(section, maxBytes: 20_000);
    }

    [TestMethod]
    public void Write_RejectsTheDictionaryAndCodePageAsProperties()
    {
        OlePropertySection withDictionary = NewSection(1252);
        withDictionary.Add(P(0, OleValue.ForInteger(OleVarType.I4, 1)));
        OlePropertySection withCodePage = NewSection(1252);
        withCodePage.Add(P(1, OleValue.ForInteger(OleVarType.I4, 1)));

        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(withDictionary));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(withCodePage));
    }

    [TestMethod]
    public void Write_RejectsACodePageWithoutAnEncodingAndOneOutOfRange()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(NewSection(31_337)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Write(NewSection(70_000)));
    }

    [TestMethod]
    public void Write_RejectsAValueWhoseTypeDoesNotFitItsKind()
    {
        OlePropertySection integer = NewSection(1252);
        integer.Add(P(2, OleValue.ForInteger(OleVarType.R8, 1)));
        OlePropertySection decimalNumber = NewSection(1252);
        decimalNumber.Add(P(2, OleValue.ForBytes(OleVarType.DecimalNumber, [1, 2, 3])));
        OlePropertySection mixedVector = NewSection(1252);
        mixedVector.Add(P(2, OleValue.ForVector(OleVarType.Vector | OleVarType.I4, [OleValue.ForInteger(OleVarType.UI1, 1)])));
        OlePropertySection shortRaw = NewSection(1252);
        shortRaw.Add(new OleProperty(2, 0, null, new byte[] { 1, 2 }));

        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(integer));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(decimalNumber));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(mixedVector));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(shortRaw));
    }

    [TestMethod]
    public void Write_RejectsMoreThanSixteenSections()
    {
        OlePropertySection[] sections = [.. Enumerable.Range(0, 17).Select(static _ => NewSection(1252))];

        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(sections));
    }

    [TestMethod]
    public void Write_RejectsNullArguments()
    {
        var stream = new OlePropertySetStream(0, 0, Guid.Empty, []);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PropertySetWriter.Write(null!, NewReporter(), PartName));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PropertySetWriter.Write(stream, null!, PartName));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PropertySetWriter.Write(stream, NewReporter(), null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PropertySetWriter.Write(stream, NewReporter(), PartName, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PropertySetWriter.Write(stream, NewReporter(), PartName, 10, 0));
    }

    // ---- Comparison ----

    private static void AssertSame(OleValue expected, OleValue actual, string message)
    {
        Assert.AreEqual(expected.VarType, actual.VarType, message);
        Assert.AreEqual(expected.Kind, actual.Kind, message);
        Assert.AreEqual(expected.Integer, actual.Integer, message);
        Assert.AreEqual(expected.Real, actual.Real, message);
        Assert.AreEqual(expected.Text, actual.Text, message);
        Assert.AreEqual(expected.ClassId, actual.ClassId, message);
        if (expected.Bytes is null)
        {
            Assert.IsNull(actual.Bytes, message);
        }
        else
        {
            CollectionAssert.AreEqual(expected.Bytes, actual.Bytes, message);
        }

        if (expected.Items is null)
        {
            Assert.IsNull(actual.Items, message);
            return;
        }

        Assert.IsNotNull(actual.Items, message);
        Assert.AreEqual(expected.Items.Count, actual.Items.Count, message);
        for (int i = 0; i < expected.Items.Count; i++)
        {
            AssertSame(expected.Items[i], actual.Items[i], message + "[" + i + "]");
        }
    }
}
