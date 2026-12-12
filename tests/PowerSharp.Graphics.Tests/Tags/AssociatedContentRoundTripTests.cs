// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Tags;

// Associated content of structure tags in the debug text form and in the binary form (T03.15.02, FR-DLS-101, FR-DLS-087, FR-DLS-104): the text lists
// each item as media type, byte length and SHA-256 and keeps the bytes out, the binary form stores them in the optional sections
// ASSOCIATED_CONTENT and CONTENT_BYTES, and both round-trip. The expected digests are computed with System.Security.Cryptography, not with the code
// under test.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-101")]
[Requirement("FR-DLS-087")]
[Requirement("FR-DLS-104")]
public sealed class AssociatedContentRoundTripTests
{
    private const string Mathml = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mi>x</mi><mo>=</mo><mn>2</mn></math>";

    private const string Header = "psdl-text 1\npage Slide 0 \"t\"\nsize 100 50\nbackground none\n";

    // 1 MiB and 4 MiB written out, not taken from the code under test (chapter 05, FR-DLS-017).
    private const int ItemLimit = 1_048_576;
    private const int ListLimit = 4_194_304;

    private const uint KindTags = 22;
    private const uint KindAssociatedContent = 28;
    private const uint KindContentBytes = 29;

    // ------------------------------------------------------------------ the text form

    [TestMethod]
    public void TheTextForm_ListsMediaTypeLengthAndSha256_AndKeepsTheBytesOut()
    {
        DisplayList list = SampleList();
        byte[] mathml = Encoding.UTF8.GetBytes(Mathml);

        string text = DisplayListTextWriter.ToText(list);

        string expected = string.Concat(
            "psdl-text 1\n",
            "page Slide 0 \"Slide 1\" lang \"en-US\"\n",
            "size 400 300\n",
            "background none\n",
            "tag1 = Tag Formula alt \"x equals 2\" lang \"en\" bbox (10 10 50 20) order 1",
            " content \"application/mathml+xml\" name \"equation.mml\" length ", mathml.Length.ToString(CultureInfo.InvariantCulture), " sha256:", Sha256(mathml),
            " content \"application/x-tex\" length 3 sha256:", Sha256("x=2"u8),
            " content \"text/plain\" length 0 sha256:", Sha256([]), "\n",
            "BeginTag tag1\n",
            "  path1 = M 0 0 L 10 0 L 10 10 L 0 10 Z\n",
            "  paint1 = Solid rgba(1 0 0 1)\n",
            "  FillPath path1 paint1 NonZero\n",
            "EndTag\n",
            "tag2 = Tag Link order 2\n",
            "BeginTag tag2\n",
            "  FillPath path1 paint1 NonZero\n",
            "EndTag\n",
            "tag3 = Tag Annot alt \"\" actual \"note\"\n",
            "BeginTag tag3\n",
            "  FillPath path1 paint1 NonZero\n",
            "EndTag\n");
        Assert.AreEqual(expected, text);
        Assert.DoesNotContain("<math", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexStringLower(mathml), text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheDigestInTheText_IsTheKnownSha256OfTheBytes()
    {
        // FIPS 180-4 example: SHA-256 of "abc", and of the empty message.
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        TagId tag = builder.AddTag(new StructureTag(
            StructureRole.Figure,
            associatedContent: [AssociatedContent.CreateText("text/plain", "abc"), AssociatedContent.Create("application/octet-stream", [])]));
        builder.BeginTag(tag);
        builder.EndTag();

        string text = DisplayListTextWriter.ToText(builder.Build());

        StringAssert.Contains(text, "content \"text/plain\" length 3 sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        StringAssert.Contains(text, "content \"application/octet-stream\" length 0 sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
    }

    [TestMethod]
    public void TheTextForm_RoundTripsWithTheBytesSuppliedByTheLookup()
    {
        DisplayList original = SampleList();
        string text = DisplayListTextWriter.ToText(original);

        DisplayList read = DisplayListTextReader.Read(text, contentLookup: LookupOf(original));

        Assert.AreEqual(text, DisplayListTextWriter.ToText(read));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(original, read));
        CollectionAssert.AreEqual(TagsOf(original), TagsOf(read));
        Assert.AreEqual(original.ContentHash, read.ContentHash);
        var formula = (StructureTag)read.Resources.Tags.AsSpan()[0];
        Assert.AreEqual(3, formula.AssociatedContent.Length);
        Assert.AreEqual("equation.mml", formula.AssociatedContent[0].Name);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Mathml), formula.AssociatedContent[0].Bytes.ToArray());
        Assert.IsNull(formula.AssociatedContent[1].Name);
        Assert.AreEqual(0, formula.AssociatedContent[2].Length);
    }

    [TestMethod]
    public void TheContentHash_DependsOnTheBytesThroughTheirDigest()
    {
        DisplayList one = ListWith(AssociatedContent.CreateText("text/plain", "one"));
        DisplayList same = ListWith(AssociatedContent.CreateText("text/plain", "one"));
        DisplayList other = ListWith(AssociatedContent.CreateText("text/plain", "two"));
        DisplayList renamed = ListWith(AssociatedContent.CreateText("text/plain", "one", "n.txt"));

        Assert.AreEqual(one.ContentHash, same.ContentHash);
        Assert.AreNotEqual(one.ContentHash, other.ContentHash);
        Assert.AreNotEqual(one.ContentHash, renamed.ContentHash);
    }

    [TestMethod]
    public void ATagWithoutContent_IsWrittenAsBefore_AndAListWithoutTagsHasNoTagLine()
    {
        DisplayList withoutTag = new DisplayListBuilder(new SizeF(100f, 50f), new PageInfo(PageKind.Slide, 0, "t")).Build();
        DisplayList plain = ListWith();

        Assert.AreEqual(Header, DisplayListTextWriter.ToText(withoutTag));
        Assert.AreEqual(Header + "tag1 = Tag Figure\nBeginTag tag1\nEndTag\n", DisplayListTextWriter.ToText(plain));
    }

    [TestMethod]
    public void HandWrittenText_CanCarryTheBytesInTheTextAndIsWrittenBackInCanonicalForm()
    {
        string text = Header
            + "tag1 = Tag Formula content \"application/mathml+xml\" name \"f.mml\" text \"<math/>\" content \"application/x-tex\" hex:782b31 content \"text/plain\" hex:\n"
            + "BeginTag tag1\nEndTag\n";

        DisplayList list = DisplayListTextReader.Read(text);

        var tag = (StructureTag)list.Resources.Tags.AsSpan()[0];
        Assert.AreEqual(3, tag.AssociatedContent.Length);
        CollectionAssert.AreEqual("<math/>"u8.ToArray(), tag.AssociatedContent[0].Bytes.ToArray());
        Assert.AreEqual("f.mml", tag.AssociatedContent[0].Name);
        CollectionAssert.AreEqual("x+1"u8.ToArray(), tag.AssociatedContent[1].Bytes.ToArray());
        Assert.AreEqual(0, tag.AssociatedContent[2].Length);
        string canonical = DisplayListTextWriter.ToText(list);
        StringAssert.Contains(canonical, "content \"application/mathml+xml\" name \"f.mml\" length 7 sha256:" + Sha256("<math/>"u8));
        StringAssert.Contains(canonical, "content \"application/x-tex\" length 3 sha256:" + Sha256("x+1"u8));
        Assert.DoesNotContain("hex:", canonical, StringComparison.Ordinal);
        DisplayList again = DisplayListTextReader.Read(canonical, contentLookup: LookupOf(list));
        Assert.AreEqual(canonical, DisplayListTextWriter.ToText(again));
    }

    [TestMethod]
    public void BothRolesAndTheReadingOrder_RoundTripInTheText()
    {
        string text = Header
            + "tag1 = Tag Link order 0\nBeginTag tag1\nEndTag\n"
            + "tag2 = Tag Annot order 2147483647\nBeginTag tag2\nEndTag\n"
            + "tag3 = Tag Link\nBeginTag tag3\nEndTag\n";

        DisplayList list = DisplayListTextReader.Read(text);

        Assert.AreEqual(text, DisplayListTextWriter.ToText(list));
        var first = (StructureTag)list.Resources.Tags.AsSpan()[0];
        var second = (StructureTag)list.Resources.Tags.AsSpan()[1];
        var third = (StructureTag)list.Resources.Tags.AsSpan()[2];
        Assert.AreEqual(StructureRole.Link, first.Role);
        Assert.AreEqual(0, first.ReadingOrder);
        Assert.AreEqual(StructureRole.Annot, second.Role);
        Assert.AreEqual(int.MaxValue, second.ReadingOrder);
        Assert.IsNull(third.ReadingOrder);
    }

    [TestMethod]
    public void ATextWithTheDigestFormAndNoLookup_IsAnErrorAtTheDigest()
    {
        string text = Header + "tag1 = Tag Formula content \"text/plain\" length 3 sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad\n";

        DisplayListTextException error = Assert.ThrowsExactly<DisplayListTextException>(() => DisplayListTextReader.Read(text));

        Assert.AreEqual(5, error.Line);
        Assert.AreEqual(50, error.Column);
        StringAssert.Contains(error.Detail, "content lookup");
    }

    [TestMethod]
    public void ALookupThatDoesNotKnowTheDigest_OrReturnsOtherBytes_IsAnErrorAtTheToken()
    {
        const string Digest = "sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        string text = Header + "tag1 = Tag Formula content \"text/plain\" length 3 " + Digest + "\n";

        DisplayListTextException unknown = Assert.ThrowsExactly<DisplayListTextException>(
            () => DisplayListTextReader.Read(text, contentLookup: static _ => null));
        DisplayListTextException shorter = Assert.ThrowsExactly<DisplayListTextException>(
            () => DisplayListTextReader.Read(text, contentLookup: static _ => new byte[] { 0x61, 0x62 }));
        DisplayListTextException other = Assert.ThrowsExactly<DisplayListTextException>(
            () => DisplayListTextReader.Read(text, contentLookup: static _ => new byte[] { 0x61, 0x62, 0x64 }));

        Assert.AreEqual(50, unknown.Column);
        StringAssert.Contains(unknown.Detail, "does not know");
        Assert.AreEqual(48, shorter.Column);
        StringAssert.Contains(shorter.Detail, "returned 2 bytes");
        Assert.AreEqual(50, other.Column);
        StringAssert.Contains(other.Detail, "SHA-256");
        Assert.AreEqual(5, unknown.Line);
        Assert.AreEqual(5, shorter.Line);
        Assert.AreEqual(5, other.Line);
    }

    [TestMethod]
    [DataRow("tag1 = Tag Formula content \"text/plain\"\n", 5, 40, "expected 'length'")]
    [DataRow("tag1 = Tag Formula content \"text\" text \"x\"\n", 5, 28, "media type")]
    [DataRow("tag1 = Tag Formula content \"text/plain\" name \"\" text \"x\"\n", 5, 46, "name")]
    [DataRow("tag1 = Tag Formula content \"text/plain\" hex:7\n", 5, 41, "even number")]
    [DataRow("tag1 = Tag Formula content \"text/plain\" length 3 hex:616263\n", 5, 50, "digest")]
    [DataRow("tag1 = Tag Formula order -1\n", 5, 26, "reading-order index")]
    [DataRow("tag1 = Tag Formula order 1 order 2\n", 5, 28, "twice")]
    [DataRow("tag1 = Tag Formula lang \"not a tag\"\n", 5, 25, "language")]
    [DataRow("tag1 = Tag Para\n", 5, 12, "structure role")]
    [DataRow("tag1 = Formula\n", 5, 8, "expected 'Tag'")]
    [DataRow("tag1 = Tag Formula color \"red\"\n", 5, 20, "unknown clause")]
    [DataRow("tag1 = Tag Formula\ntag1 = Tag Link\n", 6, 1, "already defined")]
    [DataRow("BeginTag tag1\n", 5, 10, "not defined")]
    [DataRow("tag1 = Tag Formula\nBeginTag tag1\n", 6, 1, "not closed")]
    [DataRow("EndTag\n", 5, 1, "")]
    public void ADamagedTag_IsAnErrorAtItsToken(string lines, int line, int column, string detail)
    {
        DisplayListTextException error = Assert.ThrowsExactly<DisplayListTextException>(() => DisplayListTextReader.Read(Header + lines));

        Assert.AreEqual(line, error.Line, error.Message);
        Assert.AreEqual(column, error.Column, error.Message);
        StringAssert.Contains(error.Detail, detail);
    }

    [TestMethod]
    public void AnItemAboveTheItemLimit_IsRejectedWithADiagnosticAndNotTruncated()
    {
        byte[] big = new byte[ItemLimit + 1];
        string text = Header + "tag1 = Tag Figure content \"application/octet-stream\" length " + big.Length.ToString(CultureInfo.InvariantCulture) + " sha256:" + Sha256(big) + "\n";
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();

        DisplayListTextException error = Assert.ThrowsExactly<DisplayListTextException>(
            () => DisplayListTextReader.Read(text, diagnostics: reporter, contentLookup: _ => big));

        Assert.AreEqual(5, error.Line);
        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);

        // At the limit the same text reads.
        byte[] atLimit = new byte[ItemLimit];
        string accepted = Header + "tag1 = Tag Figure content \"application/octet-stream\" length " + atLimit.Length.ToString(CultureInfo.InvariantCulture) + " sha256:" + Sha256(atLimit) + "\n";
        DisplayList list = DisplayListTextReader.Read(accepted, contentLookup: _ => atLimit);
        Assert.AreEqual(ItemLimit, ((StructureTag)list.Resources.Tags.AsSpan()[0]).AssociatedContent[0].Length);
    }

    // ------------------------------------------------------------------ the binary form

    [TestMethod]
    public void TheBinaryForm_RoundTripsEveryItemWithItsBytes_AndToTheSameBytes()
    {
        DisplayList original = SampleList();
        byte[] file = Encode(original);

        DisplayList read = PsdlReader.Read(file);

        Assert.IsNull(DisplayListComparer.FindFirstDifference(original, read));
        CollectionAssert.AreEqual(TagsOf(original), TagsOf(read));
        CollectionAssert.AreEqual(file, Encode(read));
        var formula = (StructureTag)read.Resources.Tags.AsSpan()[0];
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Mathml), formula.AssociatedContent[0].Bytes.ToArray());
        Assert.AreEqual(AssociatedContent.MathMlMediaType, formula.AssociatedContent[0].MediaType);
        Assert.AreEqual("equation.mml", formula.AssociatedContent[0].Name);
        Assert.AreEqual(0, formula.AssociatedContent[2].Length);
        Assert.AreEqual(StructureRole.Link, ((StructureTag)read.Resources.Tags.AsSpan()[1]).Role);
        Assert.AreEqual(2, ((StructureTag)read.Resources.Tags.AsSpan()[1]).ReadingOrder);
        Assert.AreEqual(StructureRole.Annot, ((StructureTag)read.Resources.Tags.AsSpan()[2]).Role);
        Assert.AreEqual(string.Empty, ((StructureTag)read.Resources.Tags.AsSpan()[2]).AlternateText);
    }

    [TestMethod]
    public void TheDebugText_IsTheSameAfterTheBinaryRoundTrip()
    {
        DisplayList original = SampleList();

        DisplayList read = PsdlReader.Read(Encode(original));

        Assert.AreEqual(DisplayListTextWriter.ToText(original), DisplayListTextWriter.ToText(read));
        Assert.AreEqual(original.ContentHash, read.ContentHash);
    }

    [TestMethod]
    public void TheBinaryToTextToBinaryChain_KeepsTheBytes()
    {
        DisplayList original = SampleList();
        DisplayList fromBinary = PsdlReader.Read(Encode(original));
        string text = DisplayListTextWriter.ToText(fromBinary);

        DisplayList fromText = DisplayListTextReader.Read(text, contentLookup: LookupOf(fromBinary));

        CollectionAssert.AreEqual(Encode(original), Encode(fromText));
    }

    [TestMethod]
    public void TheContentSections_AreOptionalAndOnlyWrittenWhenAnItemExists()
    {
        byte[] withContent = Encode(SampleList());
        byte[] withoutContent = Encode(ListWith());

        Assert.AreEqual(0u, FlagsOf(withContent, KindAssociatedContent));
        Assert.AreEqual(0u, FlagsOf(withContent, KindContentBytes));
        Assert.AreEqual(1u, FlagsOf(withContent, KindTags));
        Assert.IsNull(Find(withoutContent, KindAssociatedContent));
        Assert.IsNull(Find(withoutContent, KindContentBytes));
        Assert.IsNotNull(Find(withoutContent, KindTags));
    }

    [TestMethod]
    public void AnItemWithNoBytes_NeedsNoContentBytesSection()
    {
        DisplayList list = ListWith(AssociatedContent.Create("text/plain", []));

        byte[] file = Encode(list);
        DisplayList read = PsdlReader.Read(file);

        Assert.IsNotNull(Find(file, KindAssociatedContent));
        Assert.IsNull(Find(file, KindContentBytes));
        CollectionAssert.AreEqual(TagsOf(list), TagsOf(read));
    }

    [TestMethod]
    public void AFileWhoseTagHasContentButNoContentSections_IsMalformedAtTheTag()
    {
        byte[] file = Encode(SampleList());
        List<SectionData> sections = Split(file);
        sections.RemoveAll(static s => s.Kind is KindAssociatedContent or KindContentBytes);
        byte[] damaged = Assemble(sections);

        // The content range of the first tag runs past the 0 records of ASSOCIATED_CONTENT; it is reported at the count field, 44 bytes into the record.
        AssertRejected(damaged, "Malformed", Find(damaged, KindTags)!.Value + 8 + 44);
    }

    [TestMethod]
    public void AnItemAtTheLimitReads_AndOneByteMoreIsALimitError()
    {
        DisplayList atLimit = ListWith(AssociatedContent.Create("application/octet-stream", new byte[ItemLimit]));
        byte[] file = Encode(atLimit);
        Assert.AreEqual(ItemLimit, ((StructureTag)PsdlReader.Read(file).Resources.Tags.AsSpan()[0]).AssociatedContent[0].Length);

        List<SectionData> sections = Split(file);
        int content = sections.FindIndex(static s => s.Kind == KindAssociatedContent);
        int bytes = sections.FindIndex(static s => s.Kind == KindContentBytes);
        byte[] record = (byte[])sections[content].Body.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(8 + 12), ItemLimit + 1);
        byte[] more = new byte[sections[bytes].Body.Length + 1];
        sections[bytes].Body.CopyTo(more, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(more.AsSpan(0), ItemLimit + 1);
        sections[content] = sections[content] with { Body = record };
        sections[bytes] = sections[bytes] with { Body = more };
        byte[] damaged = Assemble(sections);

        // The length field of the first record of ASSOCIATED_CONTENT.
        AssertRejected(damaged, "Limit", Find(damaged, KindAssociatedContent)!.Value + 8 + 12);
    }

    [TestMethod]
    public void TheItemsOfOneTagAtTheListLimitRead_AndOneByteMoreIsALimitError()
    {
        AssociatedContent[] four = [Payload(ItemLimit), Payload(ItemLimit), Payload(ItemLimit), Payload(ItemLimit)];
        byte[] file = Encode(ListWith(four));
        Assert.AreEqual((long)ListLimit, ((StructureTag)PsdlReader.Read(file).Resources.Tags.AsSpan()[0]).AssociatedContentBytes);

        List<SectionData> sections = Split(file);
        int tags = sections.FindIndex(static s => s.Kind == KindTags);
        int content = sections.FindIndex(static s => s.Kind == KindAssociatedContent);
        int bytes = sections.FindIndex(static s => s.Kind == KindContentBytes);

        // A fifth item of one byte that shares the media type of the first.
        byte[] tagBody = (byte[])sections[tags].Body.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(tagBody.AsSpan(8 + 44), 5);
        byte[] records = new byte[sections[content].Body.Length + 16];
        sections[content].Body.CopyTo(records, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(records.AsSpan(0), 5);
        sections[content].Body.AsSpan(8, 8).CopyTo(records.AsSpan(sections[content].Body.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(records.AsSpan(sections[content].Body.Length + 8), ListLimit);
        BinaryPrimitives.WriteUInt32LittleEndian(records.AsSpan(sections[content].Body.Length + 12), 1);
        byte[] more = new byte[sections[bytes].Body.Length + 1];
        sections[bytes].Body.CopyTo(more, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(more.AsSpan(0), ListLimit + 1);
        sections[tags] = sections[tags] with { Body = tagBody };
        sections[content] = sections[content] with { Body = records };
        sections[bytes] = sections[bytes] with { Body = more };
        byte[] damaged = Assemble(sections);

        // The length field of the fifth record of ASSOCIATED_CONTENT.
        AssertRejected(damaged, "Limit", Find(damaged, KindAssociatedContent)!.Value + 8 + (4 * 16) + 12);
    }

    [TestMethod]
    public void AnInvalidMediaTypeInTheFile_IsMalformedAtTheRecord()
    {
        DisplayList list = ListWith(AssociatedContent.Create("text/plain", [1]));
        List<SectionData> sections = Split(Encode(list));
        int strings = sections.FindIndex(static s => s.Kind == 5);
        byte[] text = (byte[])sections[strings].Body.Clone();
        int slash = Array.IndexOf(text, (byte)'/', 8);
        Assert.IsGreaterThan(0, slash);
        text[slash] = (byte)'?';
        sections[strings] = sections[strings] with { Body = text };
        byte[] damaged = Assemble(sections);

        AssertRejected(damaged, "Malformed", Find(damaged, KindAssociatedContent)!.Value + 8);
    }

    // ------------------------------------------------------------------ lists

    // A formula with three items (MathML with a name, TeX without one, an empty item), a link with a reading order and an annotation with an
    // empty alternate text.
    private static DisplayList SampleList()
    {
        var builder = new DisplayListBuilder(new SizeF(400f, 300f), new PageInfo(PageKind.Slide, 0, "Slide 1", "en-US"));
        PathId square = builder.AddPath(Square());
        PaintId red = builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
        TagId formula = builder.AddTag(new StructureTag(
            StructureRole.Formula,
            alternateText: "x equals 2",
            language: "en",
            boundingBox: new RectangleF(10f, 10f, 50f, 20f),
            associatedContent:
            [
                AssociatedContent.CreateText(AssociatedContent.MathMlMediaType, Mathml, "equation.mml"),
                AssociatedContent.Create("application/x-tex", "x=2"u8),
                AssociatedContent.Create("text/plain", []),
            ],
            readingOrder: 1));
        TagId link = builder.AddTag(new StructureTag(StructureRole.Link, readingOrder: 2));
        TagId annotation = builder.AddTag(new StructureTag(StructureRole.Annot, alternateText: string.Empty, actualText: "note"));
        builder.BeginTag(formula);
        builder.FillPath(square, red);
        builder.EndTag();
        builder.BeginTag(link);
        builder.FillPath(square, red);
        builder.EndTag();
        builder.BeginTag(annotation);
        builder.FillPath(square, red);
        builder.EndTag();
        return builder.Build();
    }

    // The page of Header with one empty Figure tag that carries the items.
    private static DisplayList ListWith(params AssociatedContent[] items)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f), new PageInfo(PageKind.Slide, 0, "t"));
        builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Figure, associatedContent: items)));
        builder.EndTag();
        return builder.Build();
    }

    private static AssociatedContent Payload(int length)
    {
        return AssociatedContent.Create("application/octet-stream", new byte[length]);
    }

    private static Path Square()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(10f, 10f)).LineTo(new Vector2(0f, 10f)).Close()
            .ToPath();
    }

    private static object[] TagsOf(DisplayList list)
    {
        return list.Resources.Tags.AsSpan().ToArray();
    }

    // The lookup of a caller that kept the bytes: every item of every tag of the list by its digest, computed with SHA256.HashData.
    private static Func<BlobId, ReadOnlyMemory<byte>?> LookupOf(DisplayList list)
    {
        var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (object entry in list.Resources.Tags.AsSpan())
        {
            foreach (AssociatedContent item in ((StructureTag)entry).AssociatedContent)
            {
                bytes[Sha256(item.Bytes.Span)] = item.Bytes.ToArray();
            }
        }

        return id =>
        {
            if (bytes.TryGetValue(Convert.ToHexStringLower(id.ToByteArray()), out byte[]? found))
            {
                return new ReadOnlyMemory<byte>(found);
            }

            return null;
        };
    }

    private static string Sha256(ReadOnlySpan<byte> data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    // ------------------------------------------------------------------ files

    private static byte[] Encode(DisplayList list)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output);
        return output.WrittenSpan.ToArray();
    }

    private static void AssertRejected(byte[] file, string errorClass, long offset)
    {
        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => PsdlReader.Read(file));
        StringAssert.StartsWith(exception.Message, string.Create(CultureInfo.InvariantCulture, $"PSDL {errorClass} at byte offset {offset}: "));
    }

    private static int? Find(byte[] file, uint kind)
    {
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12));
        for (int i = 0; i < count; i++)
        {
            int entry = 16 + (24 * i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(entry)) == kind)
            {
                return (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(entry + 8));
            }
        }

        return null;
    }

    private static uint FlagsOf(byte[] file, uint kind)
    {
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12));
        for (int i = 0; i < count; i++)
        {
            int entry = 16 + (24 * i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(entry)) == kind)
            {
                return BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(entry + 4));
            }
        }

        throw new AssertFailedException($"The file has no section of kind {kind}.");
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
}
