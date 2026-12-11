// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Binary;

// PsdlWriter, first step (T03.10.02): header, section table, strings, paths and strokes of the PSDL binary format, docs/formats/psdl.md.
// The expected bytes are written out by hand from the tables of the format document (the one-path file is the example of its section 12
// without the paint and the command), and the layout checks read the file with a parser of their own that follows section 2.3.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-080")]
[Requirement("FR-DLS-082")]
[Requirement("FR-DLS-083")]
public sealed class PsdlWriterTests
{
    private const uint KindPage = 1;
    private const uint KindStringIndex = 4;
    private const uint KindStringBytes = 5;
    private const uint KindPaths = 6;
    private const uint KindPathVerbs = 7;
    private const uint KindPathPoints = 8;
    private const uint KindStrokes = 9;
    private const uint KindDashes = 10;

    // The file of a 100 x 50 slide with no background, the empty label and one path M 0 0 L 100 0 L 100 50 Z that no command uses.
    private static readonly string s_onePathFileHex = string.Concat(
    [
        // Header: PSDL, major 1, minor 0, flags 0, 5 sections.
        "50 53 44 4c 01 00 00 00 00 00 00 00 05 00 00 00",
        // Section table: kind, flags (1 = required), offset u64, length u64. The table ends at 16 + 5 * 24 = 136 = 0x88.
        "01 00 00 00 01 00 00 00 88 00 00 00 00 00 00 00 40 00 00 00 00 00 00 00", // PAGE at 0x88, 64 bytes
        "04 00 00 00 01 00 00 00 c8 00 00 00 00 00 00 00 10 00 00 00 00 00 00 00", // STRING_INDEX at 0xc8, 16 bytes
        "06 00 00 00 01 00 00 00 d8 00 00 00 00 00 00 00 18 00 00 00 00 00 00 00", // PATHS at 0xd8, 24 bytes
        "07 00 00 00 01 00 00 00 f0 00 00 00 00 00 00 00 0c 00 00 00 00 00 00 00", // PATH_VERBS at 0xf0, 12 bytes
        "08 00 00 00 01 00 00 00 00 01 00 00 00 00 00 00 20 00 00 00 00 00 00 00", // PATH_POINTS at 0x100, 32 bytes
        // PAGE: count 1, stride 56; width 100, height 50; background 0 0 0 0; has_background 0, Slide, reserved; index 0; label string 0;
        // language NONE; source element ref NONE; 0 commands of 0 bytes; reserved.
        "01 00 00 00 38 00 00 00 00 00 c8 42 00 00 48 42",
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
        "00 00 00 00 00 00 00 00 00 00 00 00 ff ff ff ff ff ff ff ff",
        "00 00 00 00 00 00 00 00 00 00 00 00",
        // STRING_INDEX: count 1, stride 8; the empty string at offset 0 with length 0. STRING_BYTES is empty and so absent.
        "01 00 00 00 08 00 00 00 00 00 00 00 00 00 00 00",
        // PATHS: count 1, stride 16; verbs 0 to 4, points 0 to 3.
        "01 00 00 00 10 00 00 00 00 00 00 00 04 00 00 00 00 00 00 00 03 00 00 00",
        // PATH_VERBS: count 4, stride 1; MoveTo LineTo LineTo Close; 4 bytes of padding.
        "04 00 00 00 01 00 00 00 00 01 01 04 00 00 00 00",
        // PATH_POINTS: count 3, stride 8; (0, 0) (100, 0) (100, 50).
        "03 00 00 00 08 00 00 00 00 00 00 00 00 00 00 00 00 00 c8 42 00 00 00 00 00 00 c8 42 00 00 48 42",
    ]);

    // ------------------------------------------------------------------ header and section table

    [TestMethod]
    public void Write_OnePathList_IsTheByteExactFileOfTheFormatDocument()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(100f, 0f)).LineTo(new Vector2(100f, 50f)).Close().ToPath());
        DisplayList list = builder.Build();

        byte[] bytes = Encode(list);

        Assert.AreEqual(Hex(s_onePathFileHex), Hex(bytes));
    }

    [TestMethod]
    public void Write_EmptyPage_HasOnlyThePageAndTheEmptyLabel()
    {
        DisplayList list = new DisplayListBuilder(new SizeF(10f, 20f)).Build();

        var file = PsdlFile.Read(Encode(list));

        Assert.AreEqual("1 4", Kinds(file));
        Assert.AreEqual(1u, file.Count(KindStringIndex));
    }

    [TestMethod]
    public void Write_RequiredBitIsSetOnEveryWrittenSection_AndKindsAscend()
    {
        var file = PsdlFile.Read(Encode(RichList()));

        Assert.AreEqual("1 4 5 6 7 8 9 10", Kinds(file));
        Assert.IsTrue(file.Sections.All(static section => section.Flags == 1u));
    }

    [TestMethod]
    public void Write_AppendsToWhatTheDestinationAlreadyHolds()
    {
        DisplayList list = RichList();
        var output = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> prefix = [0xAA, 0xBB, 0xCC];
        output.Write(prefix);

        PsdlWriter.Write(list, output);

        Assert.AreEqual("AABBCC", Hex(output.WrittenSpan[..3].ToArray()));
        CollectionAssert.AreEqual(Encode(list), output.WrittenSpan[3..].ToArray());
    }

    [TestMethod]
    public void Write_ToADestinationThatHandsOutExactlyTheSizeAskedFor_GivesTheSameBytes()
    {
        // A label and a path that are larger than one chunk of the writer, so strings and points are written across span boundaries.
        var builder = new DisplayListBuilder(new SizeF(100f, 100f), new PageInfo(PageKind.Slide, 0, new string('é', 5000)));
        PathBuilder path = new PathBuilder().MoveTo(new Vector2(0f, 0f));
        for (int i = 1; i < 2000; i++)
        {
            path.LineTo(new Vector2(i, i % 7));
        }

        builder.AddPath(path.ToPath());
        DisplayList list = builder.Build();
        var exact = new ExactSizeBufferWriter();

        PsdlWriter.Write(list, exact);

        Assert.IsGreaterThan(1, exact.SpanCount);
        CollectionAssert.AreEqual(Encode(list), exact.ToArray());
        Assert.AreEqual(10000u, PsdlFile.Read(exact.ToArray()).Count(KindStringBytes));
    }

    [TestMethod]
    public void Write_EveryFile_FollowsTheLayoutRules()
    {
        // Rule 6 and 8 of section 2.3 (offsets follow from the lengths, 8-byte alignment, zero padding, exact end) are checked by PsdlFile.Read.
        foreach (DisplayList list in new[] { RichList(), new DisplayListBuilder(new SizeF(1f, 1f)).Build(), OnlyEmptyPath() })
        {
            var file = PsdlFile.Read(Encode(list));

            Assert.IsTrue(file.Sections.All(static section => section.Offset % 8 == 0));
        }
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    public void Write_TwoEqualListsBuiltSeparately_AreByteIdentical()
    {
        byte[] first = Encode(RichList());
        byte[] second = Encode(RichList());

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Write_TheSameListTwice_IsByteIdentical()
    {
        DisplayList list = RichList();

        CollectionAssert.AreEqual(Encode(list), Encode(list));
    }

    // ------------------------------------------------------------------ page

    [TestMethod]
    public void Write_Page_StoresSizeBackgroundKindIndexAndStrings()
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.NotesPage, 3, "Slide 1", "en-US", "slide:257"), new ColorF(0.25f, 0.5f, 0.75f, 1f));
        var file = PsdlFile.Read(Encode(builder.Build()));

        ReadOnlySpan<byte> page = file.Records(KindPage, 56);

        // 960 = 0x44700000, 540 = 0x44070000, 0.25 = 0x3e800000, 0.5 = 0x3f000000, 0.75 = 0x3f400000, 1 = 0x3f800000. Strings sort by
        // their UTF-8 bytes: "Slide 1" (0x53) is 0, "en-US" (0x65) is 1, "slide:257" (0x73) is 2.
        Assert.AreEqual(
            Hex("00 00 70 44 00 00 07 44 00 00 80 3e 00 00 00 3f 00 00 40 3f 00 00 80 3f 01 01 00 00 03 00 00 00 00 00 00 00 01 00 00 00 02 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"),
            Hex(page.ToArray()));
        Assert.AreEqual("Slide 1|en-US|slide:257", string.Join('|', file.Strings()));
    }

    // ------------------------------------------------------------------ strings

    [TestMethod]
    public void Write_Strings_AreSortedByUtf8BytesNotByUtf16CodeUnits()
    {
        // U+FF61 is EF BD A1 in UTF-8 and U+1F600 is F0 9F 98 80, so U+FF61 sorts first; in UTF-16 U+1F600 (D83D DE00) would sort first.
        var builder = new DisplayListBuilder(new SizeF(1f, 1f), new PageInfo(PageKind.Slide, 0, "\U0001F600", sourceElementRef: "\uFF61"));
        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual("\uFF61|\U0001F600", string.Join('|', file.Strings()));
        Assert.AreEqual(Hex("ef bd a1 f0 9f 98 80"), Hex(file.Records(KindStringBytes, 1).ToArray()));
        Assert.AreEqual(Hex("00 00 00 00 03 00 00 00 03 00 00 00 04 00 00 00"), Hex(file.Records(KindStringIndex, 8).ToArray()));
        ReadOnlySpan<byte> page = file.Records(KindPage, 56);
        Assert.AreEqual(1u, BinaryPrimitives.ReadUInt32LittleEndian(page[32..]), "label");
        Assert.AreEqual(uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(page[36..]), "language");
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(page[40..]), "source element ref");
    }

    [TestMethod]
    public void Write_EqualStrings_AreStoredOnce()
    {
        var builder = new DisplayListBuilder(new SizeF(1f, 1f), new PageInfo(PageKind.Slide, 0, "slide:7", sourceElementRef: "slide:7"));
        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual("slide:7", string.Join('|', file.Strings()));
        ReadOnlySpan<byte> page = file.Records(KindPage, 56);
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(page[32..]));
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(page[40..]));
    }

    [TestMethod]
    public void Write_UnpairedSurrogate_BecomesTheReplacementCharacterAndSharesItsString()
    {
        // A lone high surrogate encodes as U+FFFD (EF BF BD), the same bytes as the label "\uFFFD", so the file has one string.
        var builder = new DisplayListBuilder(new SizeF(1f, 1f), new PageInfo(PageKind.Slide, 0, "\uD800", sourceElementRef: "\uFFFD"));
        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(Hex("ef bf bd"), Hex(file.Records(KindStringBytes, 1).ToArray()));
        Assert.AreEqual(1u, file.Count(KindStringIndex));
    }

    // ------------------------------------------------------------------ paths

    [TestMethod]
    public void Write_Paths_TileVerbsAndPointsInPathIdOrder_AndKeepNegativeZero()
    {
        var builder = new DisplayListBuilder(new SizeF(1f, 1f));
        PathId empty = builder.AddPath(Path.Empty);
        PathId negativeZero = builder.AddPath(new PathBuilder().MoveTo(new Vector2(-0f, 0f)).LineTo(new Vector2(1f, 1f)).ToPath());
        PathId positiveZero = builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).QuadTo(new Vector2(1f, 0f), new Vector2(1f, 1f)).Close().ToPath());
        Assert.AreEqual(0, empty.Index);
        Assert.AreEqual(1, negativeZero.Index);
        Assert.AreEqual(2, positiveZero.Index);

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(
            Hex("00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00" + // empty: two empty ranges at 0
                "00 00 00 00 02 00 00 00 00 00 00 00 02 00 00 00" + // verbs 0..2, points 0..2
                "02 00 00 00 03 00 00 00 02 00 00 00 03 00 00 00"), // verbs 2..5, points 2..5
            Hex(file.Records(KindPaths, 16).ToArray()));
        Assert.AreEqual(Hex("00 01 00 02 04"), Hex(file.Records(KindPathVerbs, 1).ToArray()));
        Assert.AreEqual(
            Hex("00 00 00 80 00 00 00 00 00 00 80 3f 00 00 80 3f" + // (-0, 0) (1, 1)
                "00 00 00 00 00 00 00 00 00 00 80 3f 00 00 00 00 00 00 80 3f 00 00 80 3f"), // (0, 0) (1, 0) (1, 1)
            Hex(file.Records(KindPathPoints, 8).ToArray()));
    }

    [TestMethod]
    public void Write_OnlyAnEmptyPath_WritesThePathRecordButNoVerbOrPointSection()
    {
        var file = PsdlFile.Read(Encode(OnlyEmptyPath()));

        Assert.AreEqual("1 4 6", Kinds(file));
        Assert.AreEqual(Hex("00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"), Hex(file.Records(KindPaths, 16).ToArray()));
    }

    // ------------------------------------------------------------------ strokes

    [TestMethod]
    public void Write_Strokes_StoreEveryFieldAndTileTheDashes()
    {
        var builder = new DisplayListBuilder(new SizeF(1f, 1f));
        builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Bevel, 4f, [6f, 2f, 1f, 2f], -1.5f, capsOnDashes: false));
        builder.AddStroke(StrokeStyle.Hairline);
        builder.AddStroke(new StrokeStyle(1f, StrokeCap.Square, dashArray: [3f, 3f]));

        var file = PsdlFile.Read(Encode(builder.Build()));

        // width, miter limit, dash offset, dash first, dash count, cap, join, caps on dashes, reserved. 2 = 0x40000000, 4 = 0x40800000,
        // -1.5 = 0xbfc00000, 10 = 0x41200000, 1 = 0x3f800000.
        Assert.AreEqual(
            Hex("00 00 00 40 00 00 80 40 00 00 c0 bf 00 00 00 00 04 00 00 00 02 02 00 00" +
                "00 00 00 00 00 00 20 41 00 00 00 00 04 00 00 00 00 00 00 00 00 00 01 00" +
                "00 00 80 3f 00 00 20 41 00 00 00 00 04 00 00 00 02 00 00 00 01 00 01 00"),
            Hex(file.Records(KindStrokes, 24).ToArray()));

        // 6 = 0x40c00000, 2 = 0x40000000, 1 = 0x3f800000, 3 = 0x40400000.
        Assert.AreEqual(
            Hex("00 00 c0 40 00 00 00 40 00 00 80 3f 00 00 00 40 00 00 40 40 00 00 40 40"),
            Hex(file.Records(KindDashes, 4).ToArray()));
    }

    [TestMethod]
    public void Write_SolidStrokesOnly_WritesNoDashSection()
    {
        var builder = new DisplayListBuilder(new SizeF(1f, 1f));
        builder.AddStroke(new StrokeStyle(3f));

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual("1 4 9", Kinds(file));
    }

    // ------------------------------------------------------------------ the example of the format document

    // The file of the example of docs/formats/psdl.md section 12: a 100 x 50 slide with one path, one solid red paint and one FillPath
    // command, 448 bytes in 7 sections. The lines are those of the document, 16 bytes each.
    private static readonly string s_exampleFileHex = string.Concat(
    [
        "50 53 44 4c 01 00 00 00 00 00 00 00 07 00 00 00",
        "01 00 00 00 01 00 00 00 b8 00 00 00 00 00 00 00",
        "40 00 00 00 00 00 00 00 02 00 00 00 01 00 00 00",
        "f8 00 00 00 00 00 00 00 12 00 00 00 00 00 00 00",
        "04 00 00 00 01 00 00 00 10 01 00 00 00 00 00 00",
        "10 00 00 00 00 00 00 00 06 00 00 00 01 00 00 00",
        "20 01 00 00 00 00 00 00 18 00 00 00 00 00 00 00",
        "07 00 00 00 01 00 00 00 38 01 00 00 00 00 00 00",
        "0c 00 00 00 00 00 00 00 08 00 00 00 01 00 00 00",
        "48 01 00 00 00 00 00 00 20 00 00 00 00 00 00 00",
        "0b 00 00 00 01 00 00 00 68 01 00 00 00 00 00 00",
        "58 00 00 00 00 00 00 00 01 00 00 00 38 00 00 00",
        "00 00 c8 42 00 00 48 42 00 00 00 00 00 00 00 00",
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
        "00 00 00 00 ff ff ff ff ff ff ff ff 01 00 00 00",
        "0a 00 00 00 00 00 00 00 0a 00 00 00 01 00 00 00",
        "08 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
        "01 00 00 00 08 00 00 00 00 00 00 00 00 00 00 00",
        "01 00 00 00 10 00 00 00 00 00 00 00 04 00 00 00",
        "00 00 00 00 03 00 00 00 04 00 00 00 01 00 00 00",
        "00 01 01 04 00 00 00 00 03 00 00 00 08 00 00 00",
        "00 00 00 00 00 00 00 00 00 00 c8 42 00 00 00 00",
        "00 00 c8 42 00 00 48 42 01 00 00 00 50 00 00 00",
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
        "00 00 80 3f 00 00 00 00 00 00 00 00 00 00 80 3f",
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
    ]);

    [TestMethod]
    public void Write_TheExampleOfSection12_IsTheByteExactFileOfTheFormatDocument()
    {
        // The builder always computes command bounds, which the example does not have, so the list is made with the constructor.
        var path = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(100f, 0f)).LineTo(new Vector2(100f, 50f)).Close().ToPath();
        var resources = new DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object>(
            ResourceTable.Create<PathId, Path>([path]),
            ResourceTable.Create<PaintId, Paint>([new SolidPaint(new ColorF(1f, 0f, 0f, 1f))]),
            ResourceTable.Empty<StrokeId, StrokeStyle>(),
            ResourceTable.Empty<ImageId, object>(),
            ResourceTable.Empty<GlyphRunId, object>(),
            ResourceTable.Empty<SubListId, SubList>(),
            ResourceTable.Empty<LinkId, object>(),
            ResourceTable.Empty<TagId, object>());
        var list = new DisplayList(
            new SizeF(100f, 50f),
            null,
            new PageInfo(PageKind.Slide, 0, string.Empty),
            [Command.FillPath(new PathId(0), new PaintId(0), FillRule.NonZero)],
            [],
            resources,
            CommandPayloads.EmptyInstance);

        byte[] bytes = Encode(list);

        Assert.HasCount(448, bytes);
        Assert.AreEqual(Hex(s_exampleFileHex), Hex(bytes));
    }

    [TestMethod]
    public void Write_NullArguments_Throw()
    {
        DisplayList list = new DisplayListBuilder(new SizeF(1f, 1f)).Build();

        Assert.ThrowsExactly<ArgumentNullException>(() => PsdlWriter.Write(null!, new ArrayBufferWriter<byte>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => PsdlWriter.Write(list, null!));
    }

    // ------------------------------------------------------------------ helpers

    private static DisplayList RichList()
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 4, "Slide 5", "de-DE", "slide:261"), new ColorF(1f, 1f, 1f, 1f));
        builder.AddPath(new PathBuilder().MoveTo(new Vector2(10f, 10f)).CubicTo(new Vector2(20f, 0f), new Vector2(30f, 20f), new Vector2(40f, 10f)).ToPath());
        builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(960f, 0f)).LineTo(new Vector2(960f, 540f)).Close().MoveTo(new Vector2(5f, 5f)).Close().ToPath());
        builder.AddStroke(new StrokeStyle(1.5f, StrokeCap.Round, StrokeJoin.Round, dashArray: [4f, 1f]));
        builder.AddStroke(StrokeStyle.Hairline);
        return builder.Build();
    }

    private static DisplayList OnlyEmptyPath()
    {
        var builder = new DisplayListBuilder(new SizeF(1f, 1f));
        builder.AddPath(Path.Empty);
        return builder.Build();
    }

    private static byte[] Encode(DisplayList list)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output);
        return output.WrittenSpan.ToArray();
    }

    private static string Kinds(PsdlFile file)
    {
        return string.Join(' ', file.Kinds);
    }

    private static string Hex(string spaced)
    {
        return spaced.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
    }

    private static string Hex(byte[] bytes)
    {
        return Convert.ToHexString(bytes);
    }

    // A buffer writer that hands out spans of exactly the size asked for, so every chunk boundary of the encoder is a span boundary.
    private sealed class ExactSizeBufferWriter : IBufferWriter<byte>
    {
        private readonly List<byte> _written = [];
        private byte[] _current = [];

        public int SpanCount { get; private set; }

        public void Advance(int count)
        {
            _written.AddRange(_current.AsSpan(0, count));
            _current = [];
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            SpanCount++;
            _current = new byte[Math.Max(sizeHint, 1)];
            return _current;
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            return GetMemory(sizeHint).Span;
        }

        public byte[] ToArray()
        {
            return [.. _written];
        }
    }

    // A reader of the file layout of docs/formats/psdl.md section 2, written from the document for these tests: it checks the header, the
    // table, the offsets (each section follows the previous one, rounded up to 8), the zero padding and the end of the file, and gives the
    // records of a section.
    private sealed class PsdlFile
    {
        private readonly byte[] _bytes;

        private PsdlFile(byte[] bytes, List<SectionEntry> sections)
        {
            _bytes = bytes;
            Sections = sections;
        }

        public IReadOnlyList<SectionEntry> Sections { get; }

        public uint[] Kinds => [.. Sections.Select(static section => section.Kind)];

        public static PsdlFile Read(byte[] bytes)
        {
            Assert.IsGreaterThanOrEqualTo(16, bytes.Length);
            Assert.AreEqual("PSDL", Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)));
            Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6)));
            Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)));
            int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12));
            Assert.IsGreaterThanOrEqualTo(1, count);

            var sections = new List<SectionEntry>(count);
            long expectedOffset = 16 + (24L * count);
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> entry = bytes.AsSpan(16 + (24 * i), 24);
                var section = new SectionEntry(
                    BinaryPrimitives.ReadUInt32LittleEndian(entry),
                    BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]),
                    (long)BinaryPrimitives.ReadUInt64LittleEndian(entry[8..]),
                    (long)BinaryPrimitives.ReadUInt64LittleEndian(entry[16..]));
                Assert.AreEqual(expectedOffset, section.Offset, $"offset of section {i}");
                if (i > 0)
                {
                    Assert.IsGreaterThan(sections[^1].Kind, section.Kind, "kinds ascend");
                }

                long end = section.Offset + section.Length;
                long aligned = (end + 7) / 8 * 8;
                Assert.IsLessThanOrEqualTo(bytes.Length, aligned);
                Assert.IsTrue(bytes.AsSpan((int)end, (int)(aligned - end)).IndexOfAnyExcept((byte)0) < 0, $"padding after section {i} is zero");
                uint records = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)section.Offset));
                uint stride = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)section.Offset + 4));
                Assert.AreEqual(8L + ((long)records * stride), section.Length, $"length of section {i}");
                sections.Add(section);
                expectedOffset = aligned;
            }

            Assert.AreEqual(expectedOffset, bytes.Length, "the file ends at the end of the last section rounded up to 8");
            return new PsdlFile(bytes, sections);
        }

        public uint Count(uint kind)
        {
            SectionEntry section = Sections.Single(s => s.Kind == kind);
            return BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan((int)section.Offset));
        }

        public ReadOnlySpan<byte> Records(uint kind, uint stride)
        {
            SectionEntry section = Sections.Single(s => s.Kind == kind);
            Assert.AreEqual(stride, BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan((int)section.Offset + 4)), $"stride of kind {kind}");
            return _bytes.AsSpan((int)section.Offset + 8, (int)section.Length - 8);
        }

        public string[] Strings()
        {
            ReadOnlySpan<byte> index = Records(KindStringIndex, 8);
            ReadOnlySpan<byte> bytes = Sections.Any(static s => s.Kind == KindStringBytes) ? Records(KindStringBytes, 1) : [];
            string[] strings = new string[index.Length / 8];
            for (int i = 0; i < strings.Length; i++)
            {
                int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(index[(8 * i)..]);
                int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(index[((8 * i) + 4)..]);
                strings[i] = Encoding.UTF8.GetString(bytes.Slice(offset, length));
            }

            return strings;
        }
    }

    private readonly record struct SectionEntry(uint Kind, uint Flags, long Offset, long Length);
}
