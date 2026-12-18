// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Ole;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ole;

/// <summary>
/// Tests of <see cref="PropertySetReader"/> (T22.03.05, FR-PPT-260, FR-PPT-261, SR-PPT-010): code pages 1252, 932 and 1200, dictionary names,
/// the typed values, vectors, a corrupt offset that skips one property and keeps the rest, hostile sizes and counts, and the FILETIME
/// round trip as UTC. The streams are written by <see cref="PropertySetBuilder"/> from the layout of [MS-OLEPS]; the expected texts and
/// numbers are literals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-260")]
[Requirement("FR-PPT-261")]
[Requirement("SR-PPT-010")]
public sealed class PropertySetReaderTests
{
    private static readonly Guid s_format = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    private static readonly string[] s_ps2224 = ["PS2224"];
    private static readonly string[] s_titles = ["Slide Titles", "A", "Bc"];
    private static readonly byte[] s_damage = [0x00, 0xFF, 0x80];

    private static (OlePropertySetStream? Stream, CollectingDiagnosticsSink Sink) Read(byte[] data, int maxProperties = 10_000)
    {
        var sink = new CollectingDiagnosticsSink();
        OlePropertySetStream? stream = PropertySetReader.Read(data, "\u0005SummaryInformation", new DiagnosticsReporter(sink), maxProperties);
        return (stream, sink);
    }

    private static OleProperty Get(OlePropertySetStream? stream, uint id)
    {
        Assert.IsNotNull(stream);
        Assert.AreEqual(1, stream.Sections.Count);
        Assert.IsTrue(stream.Sections[0].TryGetProperty(id, out OleProperty property), "property " + id);
        return property;
    }

    // ---- Code pages (FR-PPT-260) ----

    [TestMethod]
    public void Read_DecodesAnsiStringsWithCodePage1252()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 1252).Add(2, Typed.LpStr("Café Zoë", 1252));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual("Café Zoë", Get(stream, 2).Value!.Text);
        Assert.AreEqual(1252, stream!.Sections[0].CodePage);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_DecodesJapaneseStringsWithCodePage932()
    {
        // 0x93FA 0x967B is the Shift JIS code of 日本 and 0x8CEA the first byte pair of 語: the bytes are literals, not produced by the encoder.
        byte[] shiftJis = [0x93, 0xFA, 0x96, 0x7B, 0x8C, 0xEA, 0x00];
        byte[] typed = [0x1E, 0x00, 0x00, 0x00, (byte)shiftJis.Length, 0, 0, 0, .. shiftJis];
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 932).Add(2, typed);

        (OlePropertySetStream? stream, CollectingDiagnosticsSink _) = Read(builder.ToArray());

        Assert.AreEqual("日本語", Get(stream, 2).Value!.Text);
        Assert.AreEqual(932, stream!.Sections[0].CodePage);
    }

    [TestMethod]
    public void Read_DecodesStringsAsUtf16WithCodePage1200()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 1200).Add(2, Typed.LpStr("Привет 日本", 1200));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual("Привет 日本", Get(stream, 2).Value!.Text);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_ReportsAnOddCodePageStringSizeInAUnicodeSection()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 1200).Add(2, [0x1E, 0, 0, 0, 3, 0, 0, 0, 0x41, 0, 0, 0]).Add(3, Typed.I4(7));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.IsFalse(stream!.Sections[0].Contains(2));
        Assert.AreEqual(7, Get(stream, 3).Value!.Integer);
        CollectionAssert.AreEqual(s_ps2224, sink.Diagnostics.Select(static d => d.Code.Value).Distinct().ToArray());
    }

    [TestMethod]
    public void Read_DecodesLpwstrAsUtf16WhateverTheCodePage()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 932).Add(2, Typed.LpWStr("Ünï 日本"));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink _) = Read(builder.ToArray());

        Assert.AreEqual("Ünï 日本", Get(stream, 2).Value!.Text);
    }

    [TestMethod]
    public void Read_UsesCodePage1252WithoutACodePageProperty()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, null).Add(2, [0x1E, 0, 0, 0, 3, 0, 0, 0, 0xE9, 0x41, 0x00, 0]);

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual("éA", Get(stream, 2).Value!.Text);
        Assert.IsFalse(stream!.Sections[0].HasCodePage);
        Assert.AreEqual(1252, stream.Sections[0].CodePage);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_ReportsAnUnknownCodePageAndFallsBackTo1252()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 31337).Add(2, [0x1E, 0, 0, 0, 2, 0, 0, 0, 0xE9, 0x00, 0, 0]);

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual("é", Get(stream, 2).Value!.Text);
        CollectionAssert.AreEqual(s_ps2224, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    // ---- The dictionary ----

    [TestMethod]
    public void Read_DecodesDictionaryNamesWithTheCodePageOfTheSection()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_format, 1252);
        section.Dictionary((2, "Projekt"), (3, "Größe"));
        section.Add(2, Typed.I4(1));
        section.Add(3, Typed.I4(2));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink _) = Read(builder.ToArray());

        Assert.AreEqual("Projekt", stream!.Sections[0].Dictionary![2]);
        Assert.AreEqual("Größe", stream.Sections[0].Dictionary![3]);
    }

    [TestMethod]
    public void Read_DecodesUnicodeDictionaryNamesAndTheirPadding()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_format, 1200);
        section.Dictionary((2, "ab"), (3, "Имя"), (4, "x"));
        section.Add(2, Typed.I4(1));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual("ab", stream!.Sections[0].Dictionary![2]);
        Assert.AreEqual("Имя", stream.Sections[0].Dictionary![3]);
        Assert.AreEqual("x", stream.Sections[0].Dictionary![4]);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_DecodesJapaneseDictionaryNamesWithCodePage932()
    {
        // 日本: the Shift JIS bytes 93 FA 96 7B and the terminator.
        byte[] name = [0x93, 0xFA, 0x96, 0x7B, 0x00];
        var dictionary = new List<byte>();
        dictionary.AddRange(Typed.U32(1));
        dictionary.AddRange(Typed.U32(2));
        dictionary.AddRange(Typed.U32((uint)name.Length));
        dictionary.AddRange(name);
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format, 932).Add(0, [.. dictionary]).Add(2, Typed.I4(5));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink _) = Read(builder.ToArray());

        Assert.AreEqual("日本", stream!.Sections[0].Dictionary![2]);
    }

    [TestMethod]
    public void Read_KeepsTheDictionaryAndCodePageOutOfTheProperties()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_format, 1252);
        section.Dictionary((2, "a"));
        section.Add(2, Typed.I4(1));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink _) = Read(builder.ToArray());

        Assert.AreEqual(1, stream!.Sections[0].Properties.Count);
        Assert.AreEqual(2u, stream.Sections[0].Properties[0].Id);
    }

    // ---- Typed values ----

    [TestMethod]
    public void Read_DecodesTheScalarTypes()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format)
            .Add(2, Typed.I2(-5))
            .Add(3, Typed.I4(-123456))
            .Add(4, Typed.UI4(0xFFFFFFFE))
            .Add(5, Typed.R8(2.5))
            .Add(6, Typed.Bool(true))
            .Add(7, Typed.Bool(false))
            .Add(8, Typed.Raw(0x14, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F))
            .Add(9, Typed.Blob([1, 2, 3, 4, 5]))
            .Add(10, Typed.Raw(0x48, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10))
            .Add(11, Typed.Raw(1))
            .Add(12, Typed.Raw(0x10, 0x85));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual(-5, Get(stream, 2).Value!.Integer);
        Assert.AreEqual(-123456, Get(stream, 3).Value!.Integer);
        Assert.AreEqual(0xFFFFFFFEL, Get(stream, 4).Value!.Integer);
        Assert.AreEqual(2.5, Get(stream, 5).Value!.Real);
        Assert.AreEqual(OleValueKind.Boolean, Get(stream, 6).Value!.Kind);
        Assert.AreEqual(1, Get(stream, 6).Value!.Integer);
        Assert.AreEqual(0, Get(stream, 7).Value!.Integer);
        Assert.AreEqual(long.MaxValue, Get(stream, 8).Value!.Integer);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, Get(stream, 9).Value!.Bytes);
        Assert.AreEqual(new Guid("04030201-0605-0807-090A-0B0C0D0E0F10"), Get(stream, 10).Value!.ClassId);
        Assert.AreEqual(OleValueKind.Empty, Get(stream, 11).Value!.Kind);
        Assert.AreEqual(-123, Get(stream, 12).Value!.Integer);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_DecodesAVectorOfStringsWithPaddingOfEachElement()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.VectorLpStr(["Slide Titles", "A", "Bc"])).Add(3, Typed.I4(9));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        OleValue vector = Get(stream, 2).Value!;
        Assert.IsTrue(vector.IsVector);
        CollectionAssert.AreEqual(s_titles, vector.Items!.Select(static i => i.Text).ToArray());
        Assert.AreEqual(9, Get(stream, 3).Value!.Integer);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_DecodesAVectorOfVariants()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.VectorVariant(Typed.LpStr("Theme"), Typed.I4(1), Typed.LpStr("Slide Titles"), Typed.I4(3)));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        IReadOnlyList<OleValue> items = Get(stream, 2).Value!.Items!;
        Assert.AreEqual(4, items.Count);
        Assert.AreEqual("Theme", items[0].Text);
        Assert.AreEqual(1, items[1].Integer);
        Assert.AreEqual("Slide Titles", items[2].Text);
        Assert.AreEqual(3, items[3].Integer);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_KeepsTheRawBytesOfATypeItDoesNotInterpret()
    {
        // VT_STREAM (0x42) with a stream name: not interpreted, kept for preservation up to the next property.
        byte[] streamName = [0x42, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x41, 0x42, 0x00, 0x00];
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, streamName).Add(3, Typed.I4(1));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        OleProperty property = Get(stream, 2);
        Assert.IsNull(property.Value);
        CollectionAssert.AreEqual(streamName, property.Raw.ToArray());
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- FILETIME as UTC (SR-PPT-010) ----

    [TestMethod]
    public void FileTime_IsReadAsUtcAndRoundTrips()
    {
        // 2024-01-01T00:00:00Z: 19723 days after the Unix epoch, whose FILETIME is 116444736000000000.
        const long Ticks = 133_485_408_000_000_000L;
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.FileTime(Ticks)).Add(3, Typed.FileTime(Ticks + 5_000_000));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink _) = Read(builder.ToArray());

        Assert.IsTrue(Get(stream, 2).Value!.TryGetFileTime(out DateTimeOffset first));
        Assert.AreEqual(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), first);
        Assert.AreEqual(TimeSpan.Zero, first.Offset);
        Assert.IsTrue(Get(stream, 3).Value!.TryGetFileTime(out DateTimeOffset second));
        Assert.AreEqual(new DateTimeOffset(2024, 1, 1, 0, 0, 0, 500, TimeSpan.Zero), second);
        Assert.AreEqual(Ticks, OleValue.ToFileTime(first));
        Assert.AreEqual(Ticks + 5_000_000, OleValue.ToFileTime(second));
    }

    [TestMethod]
    public void FileTime_OutsideTheRangeOfDateTimeIsRefused()
    {
        Assert.IsFalse(OleValue.TryFileTimeToDateTimeOffset(-1, out _));
        Assert.IsFalse(OleValue.TryFileTimeToDateTimeOffset(2_650_467_744_000_000_000L, out _));
        Assert.IsTrue(OleValue.TryFileTimeToDateTimeOffset(2_650_467_743_999_999_999L, out DateTimeOffset last));
        Assert.AreEqual(9999, last.Year);
        Assert.IsTrue(OleValue.TryFileTimeToDateTimeOffset(0, out DateTimeOffset first));
        Assert.AreEqual(1601, first.Year);
    }

    // ---- Damaged input (FR-PPT-261) ----

    [TestMethod]
    public void Read_SkipsAPropertyWhoseOffsetIsOutsideTheSectionAndKeepsTheRest()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format)
            .Add(2, Typed.LpStr("kept first"))
            .Add(3, Typed.I4(1), offsetOverride: 0x00FFFFF0)
            .Add(4, Typed.I4(44));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual("kept first", Get(stream, 2).Value!.Text);
        Assert.IsFalse(stream!.Sections[0].Contains(3));
        Assert.AreEqual(44, Get(stream, 4).Value!.Integer);
        CollectionAssert.AreEqual(s_ps2224, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void Read_SkipsAPropertyWhoseOffsetPointsIntoTheTable()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.I4(1), offsetOverride: 8).Add(3, Typed.I4(2));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.IsFalse(stream!.Sections[0].Contains(2));
        Assert.AreEqual(2, Get(stream, 3).Value!.Integer);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_SkipsAStringWhoseSizeOverrunsTheSection()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format)
            .Add(2, [0x1E, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F, 0x41, 0x00, 0x00, 0x00])
            .Add(3, Typed.I4(5));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.IsFalse(stream!.Sections[0].Contains(2));
        Assert.AreEqual(5, Get(stream, 3).Value!.Integer);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_SkipsAVectorWhoseCountCannotFit()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format)
            .Add(2, [0x1E, 0x10, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 1, 2, 3, 4])
            .Add(3, Typed.I4(5));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.IsFalse(stream!.Sections[0].Contains(2));
        Assert.AreEqual(5, Get(stream, 3).Value!.Integer);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_ClampsASectionThatStatesMoreBytesThanTheStreamHolds()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.I4(8));
        byte[] data = builder.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(48), 0x00FFFFFF);

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(data);

        Assert.AreEqual(8, Get(stream, 2).Value!.Integer);
        CollectionAssert.AreEqual(s_ps2224, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void Read_ClampsAPropertyCountThatTheSectionCannotHold()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.I4(8));
        byte[] data = builder.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(52), 0x0000FFFF);

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(data);

        Assert.IsNotNull(stream);
        Assert.IsTrue(sink.Diagnostics.Count >= 1);
        Assert.IsTrue(sink.Diagnostics.All(static d => d.Code.Value == "PS2224"));
    }

    [TestMethod]
    public void Read_ReturnsNoStreamForABadHeader()
    {
        byte[] tooShort = new byte[20];
        (OlePropertySetStream? first, CollectingDiagnosticsSink firstSink) = Read(tooShort);
        byte[] bigEndian = new byte[64];
        bigEndian[0] = 0xFF;
        bigEndian[1] = 0xFE;
        (OlePropertySetStream? second, CollectingDiagnosticsSink secondSink) = Read(bigEndian);

        Assert.IsNull(first);
        Assert.IsNull(second);
        Assert.AreEqual(1, firstSink.Diagnostics.Count);
        Assert.AreEqual("PS2224", secondSink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void Read_SkipsASectionWhoseOffsetIsOutsideTheStream()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.I4(1));
        byte[] data = builder.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(44), 0x7FFFFFFF);

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(data);

        Assert.AreEqual(0, stream!.Sections.Count);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_StopsWithTheLimitExceptionWhenASectionHasMoreThanTheLimitedProperties()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_format, null);
        for (uint id = 2; id < 12; id++)
        {
            section.Add(id, Typed.I4((int)id));
        }

        var sink = new CollectingDiagnosticsSink();
        byte[] data = builder.ToArray();

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => PropertySetReader.Read(data, "x", new DiagnosticsReporter(sink), 5));
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0511"));
    }

    [TestMethod]
    public void Read_NeverReadsOutsideTheBufferWhenEveryByteOfAValidStreamIsDamaged()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_format, 1252);
        section.Dictionary((2, "name"));
        section.Add(2, Typed.LpStr("text"));
        section.Add(3, Typed.VectorLpStr(["a", "bb"]));
        section.Add(4, Typed.VectorVariant(Typed.LpStr("x"), Typed.I4(1)));
        section.Add(5, Typed.FileTime(133_485_408_000_000_000L));
        byte[] valid = builder.ToArray();

        // Every byte set to 0xFF and to 0x00 in turn, and every prefix of the stream: the reader must neither throw nor read outside.
        for (int i = 0; i < valid.Length; i++)
        {
            foreach (byte damage in s_damage)
            {
                byte[] copy = (byte[])valid.Clone();
                copy[i] = damage;
                _ = Read(copy);
            }

            _ = Read(valid[..i]);
        }
    }

    [TestMethod]
    public void Read_ReadsTwoSectionsInTheOrderOfTheTable()
    {
        Guid second = new("D5CDD505-2E9C-101B-9397-08002B2CF9AE");
        var builder = new PropertySetBuilder();
        builder.AddSection(s_format).Add(2, Typed.I4(1));
        builder.AddSection(second).Add(2, Typed.I4(2));

        (OlePropertySetStream? stream, CollectingDiagnosticsSink sink) = Read(builder.ToArray());

        Assert.AreEqual(2, stream!.Sections.Count);
        Assert.AreEqual(s_format, stream.Sections[0].FormatId);
        Assert.AreEqual(second, stream.Sections[1].FormatId);
        Assert.AreSame(stream.Sections[1], stream.FindSection(second));
        Assert.IsNull(stream.FindSection(Guid.NewGuid()));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }
}
