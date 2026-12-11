// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Tags;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-101")]
[Requirement("FR-DLS-017")]
public sealed class AssociatedContentTests
{
    private const string Mathml = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mi>x</mi><mo>=</mo><mn>2</mn></math>";

    // 1 MiB and 4 MiB written out, not taken from the code under test.
    private const int ItemLimit = 1_048_576;
    private const int ListLimit = 4_194_304;

    private static readonly byte[] s_mathmlBytes =
    [
        0x3C, 0x6D, 0x61, 0x74, 0x68, 0x20, 0x78, 0x6D, 0x6C, 0x6E, 0x73, 0x3D, 0x22, 0x68, 0x74, 0x74, 0x70, 0x3A, 0x2F, 0x2F, 0x77, 0x77, 0x77, 0x2E,
        0x77, 0x33, 0x2E, 0x6F, 0x72, 0x67, 0x2F, 0x31, 0x39, 0x39, 0x38, 0x2F, 0x4D, 0x61, 0x74, 0x68, 0x2F, 0x4D, 0x61, 0x74, 0x68, 0x4D, 0x4C, 0x22,
        0x3E, 0x3C, 0x6D, 0x69, 0x3E, 0x78, 0x3C, 0x2F, 0x6D, 0x69, 0x3E, 0x3C, 0x6D, 0x6F, 0x3E, 0x3D, 0x3C, 0x2F, 0x6D, 0x6F, 0x3E, 0x3C, 0x6D, 0x6E,
        0x3E, 0x32, 0x3C, 0x2F, 0x6D, 0x6E, 0x3E, 0x3C, 0x2F, 0x6D, 0x61, 0x74, 0x68, 0x3E,
    ];

    private static DisplayListBuilder NewBuilder(DiagnosticsReporter? reporter = null)
    {
        return new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 4, "Slide 5"), diagnostics: reporter);
    }

    private static AssociatedContent Payload(int length, string mediaType = "application/octet-stream")
    {
        return AssociatedContent.Create(mediaType, new byte[length]);
    }

    private static StructureTag Tag(params AssociatedContent[] items)
    {
        return new StructureTag(StructureRole.Figure, associatedContent: items);
    }

    // ------------------------------------------------------------------ a formula with MathML

    [TestMethod]
    public void AFormulaTagCarriesMathMlThroughTheBuilderUnchanged()
    {
        var math = AssociatedContent.CreateText(AssociatedContent.MathMlMediaType, Mathml, "equation.mml");
        var tag = new StructureTag(StructureRole.Formula, alternateText: "x equals 2", language: "en-US", associatedContent: [math]);
        DisplayListBuilder builder = NewBuilder();

        TagId id = builder.AddTag(tag);
        using (builder.Tag(id))
        {
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(new TagId(0), id);
        Assert.AreEqual(1, list.Resources.TagCount);
        var stored = (StructureTag)list.Resources[id];
        Assert.AreSame(tag, stored);
        Assert.AreEqual(StructureRole.Formula, stored.Role);
        Assert.AreEqual("x equals 2", stored.AlternateText);
        Assert.AreEqual("en-US", stored.Language);
        Assert.AreEqual(1, stored.AssociatedContent.Length);
        AssociatedContent item = stored.AssociatedContent[0];
        Assert.AreEqual("application/mathml+xml", item.MediaType);
        Assert.AreEqual("equation.mml", item.Name);
        Assert.AreEqual(s_mathmlBytes.Length, item.Length);
        CollectionAssert.AreEqual(s_mathmlBytes, item.Bytes.ToArray());
        DisplayListAssert.HasOpcodes(list, Opcode.BeginTag, Opcode.EndTag);
        Assert.AreEqual(id, list.Commands[0].AsBeginTag().Tag);
    }

    [TestMethod]
    public void ATagKeepsItsContentWhenAnotherListImportsIt()
    {
        var math = AssociatedContent.Create("application/mathml+xml", s_mathmlBytes);
        DisplayListBuilder source = NewBuilder();
        TagId tag = source.AddTag(new StructureTag(StructureRole.Formula, associatedContent: [math]));
        source.BeginTag(tag);
        source.EndTag();
        DisplayList list = source.Build();

        DisplayListBuilder target = NewBuilder();
        SubListId sub = target.ImportSubList(list);

        Assert.AreEqual(new SubListId(0), sub);
        var imported = (StructureTag)target.Build().Resources[new TagId(0)];
        Assert.AreEqual(math, imported.AssociatedContent[0]);
    }

    [TestMethod]
    public void TheItemOwnsACopyOfItsBytes()
    {
        byte[] source = [1, 2, 3];
        var item = AssociatedContent.Create("application/octet-stream", source);

        source[0] = 99;

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, item.Bytes.ToArray());
    }

    [TestMethod]
    public void CreateText_EncodesUtf8WithoutAByteOrderMark()
    {
        var item = AssociatedContent.CreateText("text/plain", "aé€\U0001F600");

        CollectionAssert.AreEqual(new byte[] { 0x61, 0xC3, 0xA9, 0xE2, 0x82, 0xAC, 0xF0, 0x9F, 0x98, 0x80 }, item.Bytes.ToArray());
        Assert.IsNull(item.Name);
        Assert.ThrowsExactly<System.Text.EncoderFallbackException>(() => AssociatedContent.CreateText("text/plain", "a\uD800b"));
    }

    [TestMethod]
    public void AnEmptyPayloadIsAnItemOfLengthZero()
    {
        var item = AssociatedContent.Create("text/plain", ReadOnlySpan<byte>.Empty);
        var text = AssociatedContent.CreateText("text/plain", string.Empty);

        Assert.AreEqual(0, item.Length);
        Assert.IsTrue(item.Bytes.IsEmpty);
        Assert.AreEqual(item, text);
    }

    // ------------------------------------------------------------------ an empty list

    [TestMethod]
    public void ATagWithoutContentHasAnEmptyList()
    {
        var tag = new StructureTag(StructureRole.P);
        var none = new StructureTag(StructureRole.P, associatedContent: []);
        DisplayListBuilder builder = NewBuilder();

        TagId id = builder.AddTag(tag);

        Assert.IsTrue(tag.AssociatedContent.IsEmpty);
        Assert.IsFalse(tag.AssociatedContent.IsDefault);
        Assert.AreEqual(tag, none);
        Assert.AreEqual(0L, tag.AssociatedContentBytes);
        Assert.AreEqual(new TagId(0), id);
    }

    [TestMethod]
    public void TheListIsCopiedAndKeepsItsOrder()
    {
        var first = AssociatedContent.CreateText("text/plain", "one");
        var second = AssociatedContent.CreateText("text/html", "two");
        List<AssociatedContent> items = [first, second];

        var tag = new StructureTag(StructureRole.Figure, associatedContent: items);
        items.Clear();

        Assert.AreEqual(2, tag.AssociatedContent.Length);
        Assert.AreSame(first, tag.AssociatedContent[0]);
        Assert.AreSame(second, tag.AssociatedContent[1]);
        Assert.AreEqual(6L, tag.AssociatedContentBytes);
    }

    // ------------------------------------------------------------------ media type syntax (RFC 6838 section 4.2)

    [TestMethod]
    [DataRow("application/mathml+xml")]
    [DataRow("a/b")]
    [DataRow("0/9")]
    [DataRow("image/svg+xml")]
    [DataRow("application/vnd.ms-powerpoint")]
    [DataRow("application/x-y_z!#$&^.+-")]
    [DataRow("TEXT/Plain")]
    public void IsValidMediaType_AcceptsTheRestrictedNames(string mediaType)
    {
        Assert.IsTrue(AssociatedContent.IsValidMediaType(mediaType));
        Assert.AreEqual(mediaType, AssociatedContent.Create(mediaType, [1]).MediaType);
    }

    [TestMethod]
    public void IsValidMediaType_AcceptsNamesOfExactly127Characters()
    {
        string name = "a" + new string('b', 126);

        Assert.IsTrue(AssociatedContent.IsValidMediaType(name + "/" + name));
        Assert.IsFalse(AssociatedContent.IsValidMediaType(name + "b/" + name));
        Assert.IsFalse(AssociatedContent.IsValidMediaType(name + "/" + name + "b"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("text")]
    [DataRow("text/")]
    [DataRow("/plain")]
    [DataRow("/")]
    [DataRow("text/plain/more")]
    [DataRow("text/plain; charset=utf-8")]
    [DataRow("text /plain")]
    [DataRow("text/pl ain")]
    [DataRow(" text/plain")]
    [DataRow("text/plain ")]
    [DataRow("-text/plain")]
    [DataRow("text/+plain")]
    [DataRow("te,xt/plain")]
    [DataRow("text/pla*n")]
    [DataRow("téxt/plain")]
    [DataRow("text/plain\n")]
    public void IsValidMediaType_RejectsEverythingElse(string? mediaType)
    {
        Assert.IsFalse(AssociatedContent.IsValidMediaType(mediaType));
        if (mediaType is not null)
        {
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => AssociatedContent.Create(mediaType, [1]));
            Assert.AreEqual("mediaType", exception.ParamName);
            Assert.ThrowsExactly<ArgumentException>(() => AssociatedContent.CreateText(mediaType, "x"));
        }
    }

    [TestMethod]
    public void AnInvalidMediaTypeNeverReachesTheBuilder()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => AssociatedContent.Create(null!, [1]));
        Assert.ThrowsExactly<ArgumentNullException>(() => AssociatedContent.CreateText("text/plain", null!));
        Assert.ThrowsExactly<ArgumentException>(() => AssociatedContent.Create("not a media type", [1]));
        DisplayListBuilder builder = NewBuilder();

        Assert.AreEqual(new TagId(0), builder.AddTag(new StructureTag(StructureRole.Figure)));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("a\tb")]
    [DataRow("a\nb")]
    [DataRow("\u007F")]
    public void AnEmptyNameOrANameWithAControlCharacterIsRejected(string name)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => AssociatedContent.Create("text/plain", [1], name));

        Assert.AreEqual("name", exception.ParamName);
    }

    // ------------------------------------------------------------------ limits (FR-DLS-017)

    [TestMethod]
    public void AnItemAtTheLimitIsAcceptedAndOneByteMoreIsRejected()
    {
        DisplayListBuilder builder = NewBuilder();

        TagId atLimit = builder.AddTag(Tag(Payload(ItemLimit)));
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => builder.AddTag(Tag(Payload(ItemLimit + 1))));

        Assert.AreEqual(new TagId(0), atLimit);
        Assert.AreEqual("MaxAssociatedContentItemBytes", exception.LimitId.Name);
        Assert.AreEqual(ItemLimit, exception.ConfiguredValue);
        Assert.AreEqual(ItemLimit + 1, exception.ObservedValue);
        Assert.AreEqual(4, exception.Location?.PageIndex);
        Assert.AreEqual("PS0511", exception.Code.Value);
        StringAssert.Contains(exception.Message, "MaxAssociatedContentItemBytes");
        Assert.AreEqual(1, builder.Build().Resources.TagCount, "The rejected tag is not stored, not even truncated.");
    }

    [TestMethod]
    public void TheItemsOfOneTagAreCheckedAgainstTheListLimit()
    {
        DisplayListBuilder builder = NewBuilder();
        AssociatedContent[] four = [Payload(ItemLimit), Payload(ItemLimit), Payload(ItemLimit), Payload(ItemLimit)];

        TagId atLimit = builder.AddTag(Tag(four));
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => builder.AddTag(Tag([.. four, Payload(1)])));

        Assert.AreEqual(new TagId(0), atLimit);
        Assert.AreEqual("MaxAssociatedContentListBytes", exception.LimitId.Name);
        Assert.AreEqual(ListLimit, exception.ConfiguredValue);
        Assert.AreEqual(ListLimit + 1, exception.ObservedValue);
        Assert.AreEqual(1, builder.Build().Resources.TagCount);
    }

    [TestMethod]
    public void TheListLimitCountsEveryTagOnItsOwn()
    {
        DisplayListBuilder builder = NewBuilder();
        AssociatedContent[] four = [Payload(ItemLimit), Payload(ItemLimit), Payload(ItemLimit), Payload(ItemLimit)];

        builder.AddTag(Tag(four));
        builder.AddTag(Tag(four));

        Assert.AreEqual(2, builder.Build().Resources.TagCount);
    }

    [TestMethod]
    public void AnOversizedItemIsReportedToTheReporterBeforeTheExceptionIsThrown()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
        DisplayListBuilder builder = NewBuilder(reporter);

        Assert.Throws<ResourceLimitExceededException>(() => builder.AddTag(Tag(Payload(ItemLimit + 1))));

        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS0511", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(4, diagnostic.Location?.PageIndex);
        bool named = false;
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            named |= argument.Value == "MaxAssociatedContentItemBytes";
        }

        Assert.IsTrue(named, "The diagnostic names the limit.");
    }

    [TestMethod]
    public void ATagThatArrivesAsAnObjectIsCheckedToo()
    {
        DisplayListBuilder builder = NewBuilder();
        object oversized = Tag(Payload(ItemLimit + 1));

        Assert.Throws<ResourceLimitExceededException>(() => builder.AddTag(oversized));
        Assert.AreEqual(new TagId(0), builder.AddTag((object)new StructureTag(StructureRole.P)));
        Assert.AreEqual(new TagId(1), builder.AddTag(new object()), "Other placeholder values are still stored as they are.");
    }

    // ------------------------------------------------------------------ the tag itself

    [TestMethod]
    public void ATagValidatesItsAttributes()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StructureTag((StructureRole)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StructureTag((StructureRole)(-1)));
        Assert.ThrowsExactly<ArgumentException>(() => new StructureTag(StructureRole.P, language: "not a tag"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StructureTag(StructureRole.P, boundingBox: new RectangleF(0f, 0f, -1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StructureTag(StructureRole.P, boundingBox: new RectangleF(float.NaN, 0f, 1f, 1f)));
        Assert.ThrowsExactly<ArgumentException>(() => new StructureTag(StructureRole.P, associatedContent: [null!]));

        var box = new RectangleF(1f, 2f, 0f, 4f);
        var tag = new StructureTag(StructureRole.Figure, string.Empty, "actual", "de", "title", box);
        Assert.AreEqual(string.Empty, tag.AlternateText);
        Assert.AreEqual("actual", tag.ActualText);
        Assert.AreEqual("de", tag.Language);
        Assert.AreEqual("title", tag.Title);
        Assert.AreEqual(box, tag.BoundingBox);
    }

    [TestMethod]
    public void EveryRoleOfTheSpecIsDefinedInOrder()
    {
        string[] expected =
        [
            "Document", "Part", "Sect", "H1", "H2", "H3", "H4", "H5", "H6", "P", "Span", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH", "TD",
            "Figure", "Caption", "Formula", "Note", "Link", "Annot",
        ];

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], ((StructureRole)i).ToString());
            Assert.AreEqual((StructureRole)i, new StructureTag((StructureRole)i).Role);
        }

        Assert.AreEqual(expected.Length, Enum.GetValues<StructureRole>().Length);
    }

    [TestMethod]
    public void TagsCompareByValue()
    {
        var math = AssociatedContent.CreateText("application/mathml+xml", Mathml);
        var tag = new StructureTag(StructureRole.Formula, "alt", "act", "en", "t", new RectangleF(0f, 1f, 2f, 3f), [math]);
        var same = new StructureTag(StructureRole.Formula, "alt", "act", "en", "t", new RectangleF(0f, 1f, 2f, 3f), [AssociatedContent.CreateText("application/mathml+xml", Mathml)]);

        Assert.AreEqual(tag, same);
        Assert.IsTrue(tag == same);
        Assert.AreEqual(tag.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(tag, new StructureTag(StructureRole.Figure, "alt", "act", "en", "t", new RectangleF(0f, 1f, 2f, 3f), [math]));
        Assert.AreNotEqual(tag, new StructureTag(StructureRole.Formula, null, "act", "en", "t", new RectangleF(0f, 1f, 2f, 3f), [math]));
        Assert.AreNotEqual(new StructureTag(StructureRole.P, string.Empty), new StructureTag(StructureRole.P));
        Assert.AreNotEqual(tag, new StructureTag(StructureRole.Formula, "alt", "act", "en", "t", new RectangleF(0f, 1f, 2f, 3f)));
        Assert.AreNotEqual(tag, new StructureTag(StructureRole.Formula, "alt", "act", "en", "t", new RectangleF(0f, 1f, 2f, 4f), [math]));
        Assert.AreNotEqual(new StructureTag(StructureRole.P, boundingBox: new RectangleF(0f, 0f, 1f, 1f)), new StructureTag(StructureRole.P, boundingBox: new RectangleF(-0f, 0f, 1f, 1f)), "Floating-point values compare by bit pattern.");
        Assert.IsTrue(tag != null);
        Assert.IsFalse(tag.Equals((object?)null));
    }

    [TestMethod]
    public void ItemsCompareByMediaTypeNameAndBytes()
    {
        var item = AssociatedContent.Create("text/plain", [1, 2], "a.txt");

        Assert.AreEqual(item, AssociatedContent.Create("text/plain", [1, 2], "a.txt"));
        Assert.AreEqual(item.GetHashCode(), AssociatedContent.Create("text/plain", [1, 2], "a.txt").GetHashCode());
        Assert.AreNotEqual(item, AssociatedContent.Create("text/plain", [1, 2]));
        Assert.AreNotEqual(item, AssociatedContent.Create("text/plain", [1, 3], "a.txt"));
        Assert.AreNotEqual(item, AssociatedContent.Create("text/html", [1, 2], "a.txt"));
        Assert.AreNotEqual(item, AssociatedContent.Create("TEXT/plain", [1, 2], "a.txt"), "Media types compare ordinally.");
        Assert.IsTrue(item != null);
    }

    [TestMethod]
    public void ToStringNamesTheRoleAndLengthButNotTheBytes()
    {
        var item = AssociatedContent.Create("application/mathml+xml", new byte[214], "x.mml");

        Assert.AreEqual("AssociatedContent application/mathml+xml \"x.mml\", 214 bytes", item.ToString());
        Assert.AreEqual("AssociatedContent text/plain, 0 bytes", AssociatedContent.Create("text/plain", []).ToString());
        Assert.AreEqual("StructureTag Formula, 1 associated content", new StructureTag(StructureRole.Formula, associatedContent: [item]).ToString());
        Assert.AreEqual("StructureTag H1", new StructureTag(StructureRole.H1).ToString());
    }
}
