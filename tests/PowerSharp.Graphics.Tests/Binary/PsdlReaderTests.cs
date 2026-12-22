// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Binary;

// PsdlReader, the managed decoder of the PSDL binary format (T03.10.04, docs/formats/psdl.md). Round trips compare with the list that was
// written: its debug text and its bytes. Rejections are checked against byte offsets read off the layout of the format document; the example
// file of section 12 of that document is the hand-written input of the layout tests.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-083")]
[Requirement("FR-DLS-085")]
[Requirement("FR-DLS-086")]
public sealed class PsdlReaderTests
{
    // The file of docs/formats/psdl.md section 12: one path, one solid paint, one FillPath command, 448 bytes.
    private const string ExampleHex =
        "50 53 44 4c 01 00 00 00 00 00 00 00 07 00 00 00" +
        "01 00 00 00 01 00 00 00 b8 00 00 00 00 00 00 00" +
        "40 00 00 00 00 00 00 00 02 00 00 00 01 00 00 00" +
        "f8 00 00 00 00 00 00 00 12 00 00 00 00 00 00 00" +
        "04 00 00 00 01 00 00 00 10 01 00 00 00 00 00 00" +
        "10 00 00 00 00 00 00 00 06 00 00 00 01 00 00 00" +
        "20 01 00 00 00 00 00 00 18 00 00 00 00 00 00 00" +
        "07 00 00 00 01 00 00 00 38 01 00 00 00 00 00 00" +
        "0c 00 00 00 00 00 00 00 08 00 00 00 01 00 00 00" +
        "48 01 00 00 00 00 00 00 20 00 00 00 00 00 00 00" +
        "0b 00 00 00 01 00 00 00 68 01 00 00 00 00 00 00" +
        "58 00 00 00 00 00 00 00 01 00 00 00 38 00 00 00" +
        "00 00 c8 42 00 00 48 42 00 00 00 00 00 00 00 00" +
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00" +
        "00 00 00 00 ff ff ff ff ff ff ff ff 01 00 00 00" +
        "0a 00 00 00 00 00 00 00 0a 00 00 00 01 00 00 00" +
        "08 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00" +
        "01 00 00 00 08 00 00 00 00 00 00 00 00 00 00 00" +
        "01 00 00 00 10 00 00 00 00 00 00 00 04 00 00 00" +
        "00 00 00 00 03 00 00 00 04 00 00 00 01 00 00 00" +
        "00 01 01 04 00 00 00 00 03 00 00 00 08 00 00 00" +
        "00 00 00 00 00 00 00 00 00 00 c8 42 00 00 00 00" +
        "00 00 c8 42 00 00 48 42 01 00 00 00 50 00 00 00" +
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00" +
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00" +
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00" +
        "00 00 80 3f 00 00 00 00 00 00 00 00 00 00 80 3f" +
        "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00";

    // Offsets in the example file, from the table of docs/formats/psdl.md section 12.
    private const int PageRecord = 0xc0;
    private const int FillPathOpcode = 0x100;
    private const int PathPoints = 0x148;
    private const int PaintRecord = 0x170;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    // ------------------------------------------------------------------ the example of the format document

    [TestMethod]
    public void TheExampleOfTheFormatDocument_ReadsAsItsTextForm()
    {
        DisplayList list = PsdlReader.Read(Example());

        Assert.AreEqual(new SizeF(100f, 50f), list.PageSize);
        Assert.IsNull(list.Background);
        Assert.AreEqual(new PageInfo(PageKind.Slide, 0, string.Empty), list.Info);
        Assert.AreEqual(1, list.CommandCount);
        FillPathView fill = list.Commands[0].AsFillPath();
        Assert.AreEqual(new PathId(0), fill.Path);
        Assert.AreEqual(new PaintId(0), fill.Paint);
        Assert.AreEqual(FillRule.NonZero, fill.FillRule);
        Path path = list.Resources.Paths.AsSpan()[0];
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.Close }, path.Verbs.ToArray());
        CollectionAssert.AreEqual(new[] { new Vector2(0f, 0f), new Vector2(100f, 0f), new Vector2(100f, 50f) }, path.Points.ToArray());
        Assert.AreEqual(new SolidPaint(s_red), list.Resources.Paints.AsSpan()[0]);
        Assert.AreEqual(0, list.Resources.SubListCount);
    }

    [TestMethod]
    public void TheExample_IsWhatTheWriterWritesForItsList_AndReadsBackToTheSameText()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        builder.FillPath(builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(100f, 0f)).LineTo(new Vector2(100f, 50f)).Close().ToPath()), builder.AddPaint(new SolidPaint(s_red)));
        DisplayList list = builder.Build();

        byte[] bytes = Encode(list);
        List<SectionData> withoutBounds = Split(bytes);
        withoutBounds.RemoveAll(static s => s.Kind == 24);

        // The builder adds the command bounds, which the example leaves out; the rest is the example byte for byte.
        CollectionAssert.AreEqual(Example(), Assemble(withoutBounds));
        Assert.AreEqual(DisplayListTextWriter.ToText(list), DisplayListTextWriter.ToText(PsdlReader.Read(bytes)));
        Assert.AreEqual(DisplayListTextWriter.ToText(list), DisplayListTextWriter.ToText(PsdlReader.Read(Example())));
    }

    // ------------------------------------------------------------------ round trips

    [TestMethod]
    [Requirement("FR-DLS-085")]
    [Requirement("FR-DLS-087")]
    public void EveryConformanceScene_ReadsBackToTheSameDebugTextAndBytes()
    {
        int roundTrips = 0;
        int minorVersion1 = 0;
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            DisplayList original = ConformanceScenes.Load(info.Name).List;
            byte[] bytes = Encode(original);

            DisplayList read = PsdlReader.Read(bytes, new PsdlReadOptions { FontFaceResolver = new BoxFaces() });

            Assert.AreEqual(DisplayListTextWriter.ToText(original), DisplayListTextWriter.ToText(read), info.Name);
            CollectionAssert.AreEqual(bytes, Encode(read), info.Name);
            Assert.IsNull(DisplayListComparer.FindFirstDifference(original, read), info.Name);
            roundTrips++;

            // A scene is a file of minor version 1 exactly when its text has a sweep gradient or a layer with a composite operator
            // (docs/formats/psdl.md section 11: the encoder writes the lowest minor version that holds the list).
            string text = DisplayListTextWriter.ToText(original);
            bool usesMinor1 = text.Contains("SweepGradient ", StringComparison.Ordinal)
                || text.Split('\n').Any(static line => line.TrimStart().StartsWith("PushLayer ", StringComparison.Ordinal) && line.Contains(" composite ", StringComparison.Ordinal));
            bool usesMinor2 = text.Split('\n').Any(static line => (line.Contains("= Tag ", StringComparison.Ordinal) && line.Contains(" scope ", StringComparison.Ordinal)) || (line.Contains("link", StringComparison.Ordinal) && line.Contains(" tip ", StringComparison.Ordinal)));
            Assert.AreEqual(usesMinor2 ? 2 : usesMinor1 ? 1 : 0, (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6)), info.Name);
            minorVersion1 += usesMinor1 ? 1 : 0;
        }

        // Every scene is encodable, the 20 sweep-gradient and composite-operator scenes (T03.14.06) as files of minor version 1.
        Assert.AreEqual(ConformanceScenes.All.Count, roundTrips);
        Assert.IsGreaterThanOrEqualTo(20, minorVersion1);
    }

    [TestMethod]
    public void AListWithEveryEncodableKind_ReadsBackToTheSameTextAndBytes()
    {
        DisplayList original = EverythingList();
        byte[] bytes = Encode(original);

        DisplayList read = PsdlReader.Read(bytes, new PsdlReadOptions { FontFaceResolver = new BoxFaces() });

        Assert.AreEqual(DisplayListTextWriter.ToText(original), DisplayListTextWriter.ToText(read));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(original, read));
        CollectionAssert.AreEqual(bytes, Encode(read));
        CollectionAssert.AreEqual(original.CommandBounds.ToArray(), read.CommandBounds.ToArray());
        for (int i = 0; i < original.Resources.SubListCount; i++)
        {
            Assert.AreEqual(original.Resources.SubLists.AsSpan()[i].Depth, read.Resources.SubLists.AsSpan()[i].Depth, $"the depth of sub-list {i}");
        }
    }

    [TestMethod]
    public void AListWithTagsAndAssociatedContent_ReadsBackEqualAndToTheSameBytes()
    {
        DisplayList original = TaggedList();
        byte[] bytes = Encode(original);

        DisplayList read = PsdlReader.Read(bytes, new PsdlReadOptions { FontFaceResolver = new BoxFaces() });

        Assert.IsNull(DisplayListComparer.FindFirstDifference(original, read));
        CollectionAssert.AreEqual(original.Resources.Tags.AsSpan().ToArray(), read.Resources.Tags.AsSpan().ToArray());
        CollectionAssert.AreEqual(bytes, Encode(read));
    }

    [TestMethod]
    public void EachFaceIdentity_IsResolvedOnce()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        var other = new BoxGlyphFontFace("Other Box");
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, [1u, 2u], "ab")), red);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 12f, [3u], "c")), red);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(other, 10f, [4u], "d")), red);
        var faces = new BoxFaces();

        DisplayList read = PsdlReader.Read(Encode(builder.Build()), new PsdlReadOptions { FontFaceResolver = faces });

        Assert.AreEqual(2, faces.Calls);
        Assert.AreEqual(3, read.Resources.GlyphRunCount);
    }

    [TestMethod]
    public void ImageHandles_AreReadWhateverTheTableChose()
    {
        DisplayList list = EverythingList();
        uint[] handles = [.. Enumerable.Range(0, list.Resources.ImageCount).Select(static i => (uint)(1000 - (7 * i)))];
        byte[] bytes = Encode(list, new PsdlWriteOptions { ImageHandles = ImageHandleTable.Create(list, handles) });

        DisplayList read = PsdlReader.Read(bytes, new PsdlReadOptions { FontFaceResolver = new BoxFaces() });

        Assert.IsNull(DisplayListComparer.FindFirstDifference(list, read));
        CollectionAssert.AreEqual(Encode(list), Encode(read));
    }

    // ------------------------------------------------------------------ damaged input

    [TestMethod]
    [Requirement("TR-DLS-004")]
    public void TruncatedInput_IsRejectedAtEveryLength()
    {
        foreach (byte[] file in new[] { Example(), Encode(EverythingList()) })
        {
            for (int length = 0; length < file.Length; length++)
            {
                byte[] truncated = file[..length];
                Assert.ThrowsExactly<InvalidDataException>(() => PsdlReader.Read(truncated, new PsdlReadOptions { FontFaceResolver = new BoxFaces() }), $"length {length}");
            }
        }
    }

    [TestMethod]
    [Requirement("TR-DLS-004")]
    public void ChangingAnyByte_EitherReadsOrThrowsInvalidDataException()
    {
        byte[] file = Encode(EverythingList());
        var options = new PsdlReadOptions { FontFaceResolver = new BoxFaces() };
        int rejected = 0;
        foreach (byte change in new byte[] { 0x01, 0x80, 0xff })
        {
            for (int offset = 0; offset < file.Length; offset++)
            {
                byte[] damaged = (byte[])file.Clone();
                damaged[offset] ^= change;
                try
                {
                    PsdlReader.Read(damaged, options);
                }
                catch (InvalidDataException)
                {
                    rejected++;
                }
                catch (Exception e)
                {
                    Assert.Fail($"Changing byte {offset} by 0x{change:x2} threw {e.GetType().Name}: {e.Message}");
                }
            }
        }

        Assert.IsGreaterThan(file.Length, rejected);
    }

    [TestMethod]
    public void AnIndexOutOfRange_IsMalformedAtItsField()
    {
        byte[] badPaint = Example();
        Put32(badPaint, FillPathOpcode + 5, 1);
        byte[] badPath = Example();
        Put32(badPath, FillPathOpcode + 1, 0xffffffff);

        AssertRejected(badPaint, "Malformed", FillPathOpcode + 5);
        AssertRejected(badPath, "Malformed", FillPathOpcode + 1);
    }

    [TestMethod]
    public void AnotherMajorVersion_IsAnUnsupportedVersion()
    {
        byte[] file = Example();
        file[4] = 2;

        AssertRejected(file, "UnsupportedVersion", 4);
    }

    [TestMethod]
    public void ANewerMinorVersion_IsRead_AndMakesUnknownValuesUnsupported()
    {
        // The decoder knows the minor versions 0 to 2 (docs/formats/psdl.md section 11); minor 3 is the first that it does not know.
        byte[] newer = Example();
        newer[6] = 4;
        byte[] newerOpcode = Example();
        newerOpcode[6] = 3;
        newerOpcode[FillPathOpcode] = 20;
        byte[] currentOpcode = Example();
        currentOpcode[6] = 2;
        currentOpcode[FillPathOpcode] = 20;
        byte[] newerPaint = Example();
        newerPaint[6] = 3;
        newerPaint[PaintRecord] = 8;
        byte[] currentPaint = Example();
        currentPaint[6] = 2;
        currentPaint[PaintRecord] = 8;
        byte[] newerFlags = Example();
        newerFlags[6] = 3;
        newerFlags[8] = 1;
        byte[] currentFlags = Example();
        currentFlags[6] = 2;
        currentFlags[8] = 1;

        Assert.AreEqual(1, PsdlReader.Read(newer).CommandCount);
        AssertRejected(newerOpcode, "Unsupported", FillPathOpcode);
        AssertRejected(currentOpcode, "Malformed", FillPathOpcode);
        AssertRejected(newerPaint, "Unsupported", PaintRecord);
        AssertRejected(currentPaint, "Malformed", PaintRecord);
        AssertRejected(newerFlags, "Unsupported", 8);
        AssertRejected(currentFlags, "Malformed", 8);
    }

    [TestMethod]
    public void BadMagicNonFiniteNumbersAndBadLayout_AreMalformed()
    {
        byte[] magic = Example();
        magic[0] = (byte)'X';
        byte[] width = Example();
        Put32(width, PageRecord, BitConverter.SingleToUInt32Bits(float.NaN));
        byte[] point = Example();
        Put32(point, PathPoints + 8 + 4, BitConverter.SingleToUInt32Bits(float.PositiveInfinity));
        byte[] longer = [.. Example(), .. new byte[8]];
        byte[] padding = Example();
        padding[0x10a] = 1;
        byte[] offset = Example();
        offset[0x18] = 0xc0;

        AssertRejected(magic, "Malformed", 0);
        AssertRejected(width, "Malformed", PageRecord);
        AssertRejected(point, "Malformed", PathPoints + 12);
        AssertRejected(longer, "Malformed", 448);
        AssertRejected(padding, "Malformed", 0x10a);
        AssertRejected(offset, "Malformed", 0x18);
    }

    [TestMethod]
    [Requirement("FR-DLS-086")]
    public void AnUnknownOptionalSection_IsSkipped()
    {
        List<SectionData> sections = Split(Example());
        sections.Add(new SectionData(30, 0, [3, 0, 0, 0, 1, 0, 0, 0, 9, 9, 9]));
        byte[] file = Assemble(sections);

        DisplayList read = PsdlReader.Read(file);

        Assert.AreEqual(DisplayListTextWriter.ToText(PsdlReader.Read(Example())), DisplayListTextWriter.ToText(read));
    }

    [TestMethod]
    [Requirement("FR-DLS-086")]
    public void AnUnknownRequiredSection_IsUnsupported()
    {
        List<SectionData> sections = Split(Example());
        sections.Add(new SectionData(30, 1, [0, 0, 0, 0, 1, 0, 0, 0]));
        byte[] file = Assemble(sections);

        // The new entry is the eighth of the table: 16 + 24 * 7.
        AssertRejected(file, "Unsupported", 184);
    }

    [TestMethod]
    [Requirement("FR-DLS-086")]
    public void AKnownSectionWithTheWrongRequiredBit_IsMalformed()
    {
        List<SectionData> sections = Split(Example());
        sections[4] = sections[4] with { Flags = 0 };

        // The flags of the fifth entry: 16 + 24 * 4 + 4.
        AssertRejected(Assemble(sections), "Malformed", 116);
    }

    [TestMethod]
    [Requirement("FR-DLS-086")]
    public void ALongerRecord_IsReadUpToTheKnownFields_AndItsAppendedFieldsMustBeZero()
    {
        List<SectionData> sections = Split(Example());
        int paints = sections.FindIndex(static s => s.Kind == 11);
        byte[] body = sections[paints].Body;
        byte[] longer = [1, 0, 0, 0, 84, 0, 0, 0, .. body.AsSpan(8, 80), 0, 0, 0, 0];
        sections[paints] = sections[paints] with { Body = longer };
        byte[] file = Assemble(sections);
        byte[] nonZero = (byte[])file.Clone();
        int appended = FindSection(file, 11) + 8 + 80;
        nonZero[appended + 2] = 5;

        Assert.AreEqual(new SolidPaint(s_red), PsdlReader.Read(file).Resources.Paints.AsSpan()[0]);
        AssertRejected(nonZero, "Unsupported", appended + 2);
    }

    [TestMethod]
    public void ADamagedLinkTarget_IsMalformedAtItsField()
    {
        // One link to page 2 (docs/formats/psdl.md section 5.10).
        byte[] good = LinkFile(1, 0, 0, 0, 2, 0, 0, 0);
        int record = FindSection(good, 21) + 8;

        Assert.AreEqual(LinkTarget.ToPage(2), PsdlReader.Read(good).Resources.Links.AsSpan()[0]);
        AssertRejected(LinkFile(4, 0, 0, 0, 2, 0, 0, 0), "Malformed", record);
        AssertRejected(LinkFile(1, 1, 0, 0, 2, 0, 0, 0), "Malformed", record + 1);
        AssertRejected(LinkFile(1, 0, 0, 1, 2, 0, 0, 0), "Malformed", record + 3);
        AssertRejected(LinkFile(1, 0, 0, 0, 2, 0, 0, 0x80), "Malformed", record);
        AssertRejected(LinkFile(2, 5, 0, 0, 0, 0, 0, 0), "Malformed", record + 1);
        AssertRejected(LinkFile(2, 4, 0, 0, 1, 0, 0, 0), "Malformed", record + 4);
        AssertRejected(LinkFile(0, 0, 0, 0, 99, 0, 0, 0), "Malformed", record + 4);
    }

    private static byte[] LinkFile(params byte[] start)
    {
        List<SectionData> sections = Split(Example());
        sections.Add(new SectionData(21, 1, [1, 0, 0, 0, 16, 0, 0, 0, .. start, .. new byte[8]]));
        sections.Sort(static (a, b) => a.Kind.CompareTo(b.Kind));
        return Assemble(sections);
    }

    [TestMethod]
    public void UnbalancedScopes_AreMalformedAtTheCommand()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 5f));
        builder.FillPath(builder.AddPath(Triangle()), red);
        builder.PopTransform();
        byte[] file = Encode(builder.Build());

        // The stream is PushTransform (1 + 24 bytes), FillPath (1 + 9) and PopTransform at byte 35 of COMMANDS.
        int pop = FindSection(file, 2) + 8 + 35;
        Assert.AreEqual(2, file[pop]);
        byte[] wrongKind = (byte[])file.Clone();
        wrongKind[pop] = 5;
        byte[] noPop = (byte[])file.Clone();
        noPop[pop] = 14;

        AssertRejected(wrongKind, "Malformed", pop);
        AssertRejected(noPop, "Malformed", pop);
    }

    [TestMethod]
    public void ACycleOfSubLists_IsMalformed()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        PathId triangle = builder.AddPath(Triangle());
        DisplayListBuilder inner = builder.BeginSubList();
        inner.FillPath(triangle, red);
        SubListId first = inner.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.DrawList(first);
        SubListId second = outer.EndSubList();
        builder.DrawList(second);
        byte[] file = Encode(builder.Build());

        // COMMANDS: the page stream (DrawList, 29 bytes), sub-list 0 (FillPath, 10 bytes), sub-list 1 (DrawList 0, 29 bytes).
        int target = FindSection(file, 2) + 8 + 29 + 10 + 1;
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(target)));
        Put32(file, target, 1);

        // The cycle is reported at the SUBLISTS record of sub-list 1.
        AssertRejected(file, "Malformed", FindSection(file, 3) + 8 + 12);
    }

    [TestMethod]
    public void Limits_AreApplied()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        PathId triangle = builder.AddPath(Triangle());
        PathId square = builder.AddPath(Square());
        DisplayListBuilder level1 = builder.BeginSubList();
        level1.FillPath(triangle, red);
        SubListId one = level1.EndSubList();
        DisplayListBuilder level2 = builder.BeginSubList();
        level2.DrawList(one);
        SubListId two = level2.EndSubList();
        builder.DrawList(two);
        builder.FillPath(square, red);
        byte[] file = Encode(builder.Build());
        int page = FindSection(file, 1) + 8;
        int subLists = FindSection(file, 3) + 8;

        AssertRejected(file, "Limit", page + 44, ResourceLimits.Server with { MaxDisplayListCommands = 1 });
        AssertRejected(file, "Limit", FindSection(file, 6), ResourceLimits.Server with { MaxDisplayListResourcesPerKind = 1 });
        AssertRejected(file, "Limit", FindSection(file, 8), ResourceLimits.Server with { MaxDisplayListPathPoints = 6 });
        AssertRejected(file, "Limit", subLists + 12, ResourceLimits.Server with { MaxSubListDepth = 1 });
        AssertRejected(file, "Limit", 0, ResourceLimits.Server with { MaxInputBytes = file.Length - 1 });
        Assert.AreEqual(2, PsdlReader.Read(file, new PsdlReadOptions { Limits = ResourceLimits.Server with { MaxSubListDepth = 2 } }).CommandCount);
    }

    [TestMethod]
    public void InvalidUtf8AndDuplicateImageHandles_AreMalformed()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f), new PageInfo(PageKind.Slide, 0, "ab"));
        builder.AddImage(ImageResource.CreateRaster(Blob(1), ImageFormat.Png, new Size2I(2, 2)));
        builder.AddImage(ImageResource.CreateRaster(Blob(2), ImageFormat.Png, new Size2I(2, 2)));
        byte[] file = Encode(builder.Build());
        int text = FindSection(file, 5) + 8;
        Assert.AreEqual((byte)'a', file[text]);
        byte[] utf8 = (byte[])file.Clone();
        utf8[text] = 0xc0;
        int images = FindSection(file, 13) + 8;
        byte[] handles = (byte[])file.Clone();
        Put32(handles, images + 128 + 4, 0);

        AssertRejected(utf8, "Malformed", text);
        AssertRejected(handles, "Malformed", images + 128 + 4);
    }

    [TestMethod]
    public void GlyphRuns_NeedTheirInformationAndAResolverThatKnowsTheFace()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, [1u], "a")), builder.AddPaint(new SolidPaint(s_red)));
        DisplayList list = builder.Build();
        byte[] withInfo = Encode(list);
        byte[] withoutInfo = Encode(list, new PsdlWriteOptions { IncludeGlyphRunInfo = false });
        int runInfo = FindSection(withInfo, 25) + 8;

        AssertRejected(withInfo, "Unsupported", runInfo);
        AssertRejected(withInfo, "Unsupported", runInfo, faces: new NoFaces());
        AssertRejected(withoutInfo, "Unsupported", FindSection(withoutInfo, 16));
        Assert.AreEqual(1, PsdlReader.Read(withInfo, new PsdlReadOptions { FontFaceResolver = new BoxFaces() }).Resources.GlyphRunCount);
    }

    [TestMethod]
    public void GlyphRuns_KeepTheirSyntheticStyleThroughTheFile()
    {
        var style = new SyntheticStyle(0.0625f, 0.25f);
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, [1u, 2u], "ab")), red);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, [1u, 2u], "ab", style: style)), red);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, [1u], "a", style: new SyntheticStyle(0.125f, -0.5f))), red);
        DisplayList list = builder.Build();
        byte[] file = Encode(list);

        DisplayList read = PsdlReader.Read(file, new PsdlReadOptions { FontFaceResolver = new BoxFaces() });

        Assert.AreEqual(3, read.Resources.GlyphRunCount, "The runs differ in their style, so they are three resources.");
        Assert.AreEqual(SyntheticStyle.None, ((GlyphRun)read.Resources[new GlyphRunId(0)]).SyntheticStyle);
        Assert.AreEqual(style, ((GlyphRun)read.Resources[new GlyphRunId(1)]).SyntheticStyle);
        Assert.AreEqual(new SyntheticStyle(0.125f, -0.5f), ((GlyphRun)read.Resources[new GlyphRunId(2)]).SyntheticStyle);
        Assert.IsNull(DisplayListComparer.FindFirstDifference(list, read));
        Assert.AreEqual(DisplayListTextWriter.ToText(list), DisplayListTextWriter.ToText(read));
        CollectionAssert.AreEqual(file, Encode(read));
    }

    [TestMethod]
    public void GlyphRuns_WithABoldWidthOrAnObliqueAngleOutOfRange_AreMalformed()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, [1u], "a", style: new SyntheticStyle(0.0625f, 0.25f))), builder.AddPaint(new SolidPaint(s_red)));
        byte[] file = Encode(builder.Build());
        int record = FindSection(file, 16) + 8;
        var faces = new BoxFaces();
        Assert.AreEqual(1, PsdlReader.Read(file, new PsdlReadOptions { FontFaceResolver = faces }).Resources.GlyphRunCount);

        // The bold width is the f32 at 12 of the 24-byte record and the angle the one at 16.
        byte[] negative = (byte[])file.Clone();
        BinaryPrimitives.WriteSingleLittleEndian(negative.AsSpan(record + 12), -0.5f);
        byte[] flat = (byte[])file.Clone();
        BinaryPrimitives.WriteSingleLittleEndian(flat.AsSpan(record + 16), MathF.PI / 2f);

        AssertRejected(negative, "Malformed", record + 12, faces: faces);
        AssertRejected(flat, "Malformed", record + 16, faces: faces);
    }

    [TestMethod]
    public void NullOptions_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PsdlReader.Read(Example(), null!));
    }

    // ------------------------------------------------------------------ lists

    // Every command, paint, stroke, image, image effect, layer effect, mask kind and glyph-run form that version 1.0 encodes, except tags.
    private static DisplayList EverythingList()
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.NotesPage, 4, "Notes 5", "de-DE", "slide:260"), new ColorF(0.5f, 0.25f, 1f, 1f));
        PathId triangle = builder.AddPath(Triangle());
        PathId square = builder.AddPath(Square());
        PathId curve = builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(10f, 10f)).QuadTo(new Vector2(50f, 0f), new Vector2(90f, 10f)).CubicTo(new Vector2(100f, 40f), new Vector2(60f, 90f), new Vector2(10f, 90f)).Close()
            .MoveTo(new Vector2(-0f, 200f)).LineTo(new Vector2(30f, 220f))
            .ToPath());
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        StrokeId dashed = builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Bevel, 4f, [3f, 1f, 0.5f, 1f], -1.5f, false));
        StrokeId hairline = builder.AddStroke(new StrokeStyle(0f));

        DisplayListBuilder tileDraw = builder.BeginSubList();
        tileDraw.FillPath(triangle, red);
        SubListId tile = tileDraw.EndSubList();
        DisplayListBuilder maskDraw = builder.BeginSubList();
        maskDraw.FillPath(square, red);
        SubListId maskContent = maskDraw.EndSubList();
        DisplayListBuilder vectorDraw = builder.BeginSubList();
        vectorDraw.FillPath(triangle, red);
        SubListId vectorContent = vectorDraw.EndSubList();

        var effects = ImageEffectChain.Create(
            new AlphaBiLevelEffect(0.5f),
            new AlphaCeilingEffect(),
            new AlphaFloorEffect(),
            new AlphaInverseEffect(new ColorF(0.25f, 0.5f, 0.75f, 1f)),
            new AlphaInverseEffect(),
            new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect(), new AlphaModulateEffect(ImageEffectChain.Create(new BiLevelEffect(0.25f))), new AlphaModulateEffect(ImageEffectChain.Empty))),
            new AlphaModulateFixedEffect(0.5f),
            new AlphaReplaceEffect(0.75f),
            new BiLevelEffect(0.5f),
            new BlurImageEffect(2f, false),
            new ColorChangeEffect(s_red, s_blue, false),
            new ColorReplaceEffect(s_blue),
            new DuotoneEffect(s_red, s_blue),
            new FillOverlayImageEffect(red, BlendMode.Multiply),
            new GrayscaleEffect(),
            new HslEffect(new Angle(5_400_000), 0.25f, -0.5f),
            new LuminanceEffect(0.25f, -0.25f),
            new TintEffect(new Angle(100), -0.5f));
        ImageId raster = builder.AddImage(ImageResource.CreateRaster(Blob(1), ImageFormat.Png, new Size2I(640, 480), 96f, 72f, ImageColorSpace.ProfiledRgb, Blob(33), new RectangleF(0.25f, 0f, 0.5f, 1f), effects));
        ImageId vector = builder.AddImage(ImageResource.CreateVector(Blob(65), ImageFormat.Svg, vectorContent, new SizeF(200f, 100f), null, ImageEffectChain.Create(new GrayscaleEffect()), new Size2I(20, 0)));
        ImageId plain = builder.AddImage(ImageResource.CreateRaster(Blob(97), ImageFormat.Jpeg, new Size2I(4, 4)));

        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(0.5f, s_red), new GradientStop(0.5f, s_blue), new GradientStop(1f, s_blue)]);
        var skew = new Matrix3x2(1f, 0.25f, -0.25f, 1f, 3f, 4f);
        PaintId linear = builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(100f, 0f), stops, ExtendMode.Repeat, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, skew));
        PaintId radial = builder.AddPaint(new RadialGradientPaint(new PointF(40f, 40f), 0f, new PointF(50f, 50f), 50f, GradientStops.Create([new GradientStop(0.25f, s_blue)]), ExtendMode.Reflect));
        PaintId rect = builder.AddPaint(new RectGradientPaint(new RectangleF(40f, 40f, 0f, 0f), new RectangleF(0f, 0f, 100f, 100f), stops, GradientSpace.LinearSrgb));
        PaintId shape = builder.AddPaint(new ShapeGradientPaint(square, new RectangleF(20f, 20f, 10f, 10f), stops, alphaInterpolation: AlphaInterpolation.Straight, transform: skew));
        PaintId patternSub = builder.AddPaint(PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 6f, 6f), skew));
        PaintId patternImage = builder.AddPaint(PatternPaint.FromImage(plain, new RectangleF(0f, 0f, 8f, 4f)));
        PaintId imagePaint = builder.AddPaint(new ImagePaint(raster, ImageTileMode.FlipXY, ImageAlignment.Center, 0.5f, 2f, skew));

        GlyphRunId horizontal = builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 12f, [72u, 105u], "Hi", "en", 1));
        GlyphRunId vertical = builder.AddGlyphRun(GlyphRun.Create(
            new BoxGlyphFontFace(weight: 700, style: FontFaceStyle.Italic, faceIndex: 2),
            20f,
            [30u, 31u, 32u],
            GlyphPositions.Create([20f, 20f, -0f], [new PointF(0f, 0f), new PointF(1f, -2f), new PointF(0f, 0f)]),
            new PointF(300f, 50f),
            GlyphOrientation.Vertical,
            0,
            null,
            "abc",
            [new GlyphCluster(0, 2), new GlyphCluster(0, 2), new GlyphCluster(2, 1)],
            [VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90, VerticalGlyphForm.Upright]));
        GlyphRunId textless = builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 8f, [5u], string.Empty, null, 0));

        byte[] table = [.. Enumerable.Range(0, SoftMask.TransferTableLength).Select(static i => (byte)(255 - i))];
        var stack = EffectStack.Create(
            new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 4f, 3f, 0.785f, 1.5f, 0.5f, 0.1f, -0.1f, EffectAlignment.TopLeft, false),
            new InnerShadowEffect(s_blue, 2f, 1f, 3.14f),
            new GlowEffect(s_red, 5f),
            new SoftEdgeEffect(1.5f),
            new ReflectionEffect(1f, 0.5f, 0f, 0f, 0.9f, 2f, 1.57f, 1.57f, 1f, -1f, 0f, 0f, EffectAlignment.BottomLeft, false),
            new BlurEffect(3f, true),
            new FillOverlayEffect(linear, BlendMode.Screen));

        builder.BeginElement("slide:260/shape:1");
        builder.PushLayer(new LayerParams(0.5f, BlendMode.Multiply, true, triangle, SoftMask.CreateAlpha(maskContent, table), stack, new RectangleF(0f, 0f, 500f, 500f)));
        builder.FillPath(square, linear, FillRule.EvenOdd);
        builder.FillPath(curve, radial);
        builder.StrokePath(curve, dashed, rect);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(maskContent, new ColorF(0.5f, 0.5f, 0.5f, 1f), table)));
        builder.FillPath(square, shape);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(0.75f, mask: SoftMask.CreateLuminosity(maskContent)));
        builder.FillPath(square, patternSub);
        builder.PopLayer();
        builder.EndElement();
        builder.PushTransform(Matrix3x2.CreateTranslation(100f, 100f));
        builder.PushClip(square, FillRule.EvenOdd, false);
        builder.FillPath(square, patternImage);
        builder.StrokePath(triangle, hairline, imagePaint);
        builder.DrawImage(raster, Matrix3x2.CreateScale(40f, 30f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bicubic, 0.5f);
        builder.DrawImage(vector, Matrix3x2.CreateScale(50f, 25f), new RectangleF(0.25f, 0.25f, 1.5f, 0.5f), ImageInterpolation.Nearest);
        builder.PopClip();
        builder.PopTransform();
        builder.BeginArtifact(ArtifactKind.Pagination);
        builder.DrawGlyphRun(horizontal, red);
        builder.EndArtifact();
        builder.PushClipGlyphs(horizontal);
        builder.FillPath(curve, red);
        builder.PopClip();
        builder.DrawGlyphRun(vertical, red, dashed, linear);
        builder.DrawGlyphRun(textless, null, hairline, red);

        DisplayListBuilder group = builder.BeginSubList();
        group.BeginElement("slide:260/shape:2");
        group.PushLayer(new LayerParams(0.25f, effects: EffectStack.Create(new GlowEffect(s_blue, 2f))));
        group.DrawList(tile, Matrix3x2.CreateRotation(0.5f));
        group.PopLayer();
        group.EndElement();
        SubListId groupId = group.EndSubList();
        builder.DrawList(groupId, Matrix3x2.CreateTranslation(400f, 300f));
        return builder.Build();
    }

    private static DisplayList TaggedList()
    {
        var builder = new DisplayListBuilder(new SizeF(400f, 300f), new PageInfo(PageKind.Slide, 0, "Slide 1", "en-US"));
        PathId square = builder.AddPath(Square());
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        TagId document = builder.AddTag(new StructureTag(StructureRole.Document, title: "Deck"));
        TagId formula = builder.AddTag(new StructureTag(
            StructureRole.Formula,
            alternateText: string.Empty,
            actualText: "x squared",
            language: "en",
            boundingBox: new RectangleF(10f, 10f, 50f, 0f),
            associatedContent: [AssociatedContent.CreateText(AssociatedContent.MathMlMediaType, "<math/>"), AssociatedContent.Create("application/x-tex", [0x78, 0x5e, 0x32], "source.tex")],
            readingOrder: 3));
        TagId figure = builder.AddTag(new StructureTag(StructureRole.Figure, alternateText: "A square", readingOrder: 0));
        TagId annotation = builder.AddTag(new StructureTag(StructureRole.Annot));
        builder.BeginTag(document);
        builder.BeginTag(formula);
        builder.FillPath(square, red);
        builder.EndTag();
        builder.BeginElement("slide:256/shape:3");
        builder.BeginTag(figure);
        builder.FillPath(square, red);
        builder.EndTag();
        builder.EndElement();
        builder.EndTag();
        builder.BeginTag(annotation);
        builder.FillPath(square, red);
        builder.EndTag();
        return builder.Build();
    }

    private static GlyphRun Run(IFontFaceRef face, float emSize, uint[] glyphIds, string text, string? language = null, int bidiLevel = 0, SyntheticStyle style = default)
    {
        float[] advances = [.. glyphIds.Select(_ => emSize * 0.6f)];
        GlyphCluster[] clusters = [.. Enumerable.Range(0, glyphIds.Length).Select(i => new GlyphCluster(Math.Min(i, text.Length), text.Length == 0 ? 0 : 1))];
        return GlyphRun.Create(face, emSize, glyphIds, GlyphPositions.FromAdvances(advances), new PointF(50f, 60f), GlyphOrientation.Horizontal, bidiLevel, language, text, clusters, new VerticalGlyphForm[glyphIds.Length], style);
    }

    private static Path Triangle()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(10f, 10f)).Close().ToPath();
    }

    private static Path Square()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(50f, 0f)).LineTo(new Vector2(50f, 50f)).LineTo(new Vector2(0f, 50f)).Close().ToPath();
    }

    // The blob whose digest is the 32 bytes first, first + 1, ...
    private static BlobId Blob(int first)
    {
        return new BlobId([.. Enumerable.Range(first, 32).Select(static i => (byte)i)]);
    }

    // ------------------------------------------------------------------ files

    private static byte[] Example()
    {
        return Convert.FromHexString(ExampleHex.Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    private static byte[] Encode(DisplayList list)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output);
        return output.WrittenSpan.ToArray();
    }

    private static byte[] Encode(DisplayList list, PsdlWriteOptions options)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output, options);
        return output.WrittenSpan.ToArray();
    }

    private static void Put32(byte[] file, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);
    }

    private static void AssertRejected(byte[] file, string errorClass, long offset, ResourceLimits? limits = null, IFontFaceResolver? faces = null)
    {
        var options = new PsdlReadOptions { Limits = limits, FontFaceResolver = faces };
        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => PsdlReader.Read(file, options));
        StringAssert.StartsWith(exception.Message, string.Create(CultureInfo.InvariantCulture, $"PSDL {errorClass} at byte offset {offset}: "));
    }

    // The offset of a section of a well-formed file, from its table entry.
    private static int FindSection(byte[] file, uint kind)
    {
        foreach ((uint Kind, int Offset, int Length) entry in Entries(file))
        {
            if (entry.Kind == kind)
            {
                return entry.Offset;
            }
        }

        throw new AssertFailedException($"The file has no section of kind {kind}.");
    }

    private static IEnumerable<(uint Kind, int Offset, int Length)> Entries(byte[] file)
    {
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12));
        for (int i = 0; i < count; i++)
        {
            int entry = 16 + (24 * i);
            yield return (
                BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(entry)),
                (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(entry + 8)),
                (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(entry + 16)));
        }
    }

    private static List<SectionData> Split(byte[] file)
    {
        var sections = new List<SectionData>();
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12));
        for (int i = 0; i < count; i++)
        {
            int entry = 16 + (24 * i);
            uint kind = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(entry));
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(entry + 4));
            int offset = (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(entry + 8));
            int length = (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(entry + 16));
            sections.Add(new SectionData(kind, flags, file[offset..(offset + length)]));
        }

        return sections;
    }

    // Lays out a file by the rules of docs/formats/psdl.md section 2.3: the header, the table, then each section at the next multiple of 8.
    private static byte[] Assemble(IReadOnlyList<SectionData> sections)
    {
        var file = new List<byte>();
        file.AddRange("PSDL"u8.ToArray());
        file.AddRange([1, 0, 0, 0, 0, 0, 0, 0]);
        file.AddRange(BitConverter.GetBytes((uint)sections.Count));
        long offset = 16 + (24L * sections.Count);
        foreach (SectionData section in sections)
        {
            file.AddRange(BitConverter.GetBytes(section.Kind));
            file.AddRange(BitConverter.GetBytes(section.Flags));
            file.AddRange(BitConverter.GetBytes((ulong)offset));
            file.AddRange(BitConverter.GetBytes((ulong)section.Body.Length));
            offset = (offset + section.Body.Length + 7) / 8 * 8;
        }

        foreach (SectionData section in sections)
        {
            file.AddRange(section.Body);
            while (file.Count % 8 != 0)
            {
                file.Add(0);
            }
        }

        return [.. file];
    }

    private sealed record SectionData(uint Kind, uint Flags, byte[] Body);

    // Resolves a face identity to the box-glyph face with the same family, weight, style and face index, and counts the calls.
    private sealed class BoxFaces : IFontFaceResolver
    {
        public int Calls { get; private set; }

        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            Calls++;
            var face = new BoxGlyphFontFace(identity.Family, identity.Weight, identity.Style, identity.FaceIndex);
            return identity.Stretch == FontFaceStretch.Normal && face.Identity.Equals(identity) ? face : null;
        }
    }

    private sealed class NoFaces : IFontFaceResolver
    {
        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            return null;
        }
    }
}
