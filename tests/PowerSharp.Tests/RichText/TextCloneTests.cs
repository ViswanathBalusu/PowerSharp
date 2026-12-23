// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of <c>TextBody.Clone()</c> and <c>Paragraph.Clone()</c> (T11.29.02, FR-TXT-010, spec 11 sections 3.2 invariant 7 and 6.6): a
/// deep, detached copy of every declared value, every kind of inline item and all preserved content, with new field identifiers, and the
/// translation of relationship IDs and hyperlink targets that the cloners of shapes and slides ask for (T01.05.02).
/// </summary>
/// <remarks>
/// The members of the model are found by reflection over the declared fields of every node type of the text model, so that a member
/// added to one of them fails these tests until the fixture sets it and the clone copies it: <see cref="Fixture_DeclaresEveryFieldOfEveryNodeType"/>
/// names a field the fixture does not set, and <see cref="AssertCopied"/> names a field the copy does not hold.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-010")]
[Requirement("FR-TXT-011")]
public sealed class TextCloneTests
{
    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string MathNamespace = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string MarkerNamespace = "urn:example:clone";
    private static readonly Guid s_seed = new("5b3c2a10-7e4d-4c19-8a66-0f1e2d3c4b5a");
    private static readonly Guid s_fileId = new("A1B2C3D4-0000-4000-8000-0000000000F1");
    private static readonly string[] s_nodeTypeNames = ["LineBreak", "ListStyle", "MathItem", "Paragraph", "ParagraphProperties", "PreservedInline", "Run", "RunProperties", "TextBody", "TextBodyProperties", "TextField"];
    private static readonly string[] s_itemKinds = ["Run", "LineBreak", "TextField", "MathItem", "PreservedInline", "Run"];

    // ---- Every declared member is copied ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BodyClone_CopiesEveryDeclaredField(bool tokens)
    {
        TextBody source = NewBody(tokens);
        Assert.AreEqual(!tokens, source.IsLayoutDirty, "The fixture is built so that one body is dirty and the other is clean.");

        TextBody copy = source.Clone();

        AssertCopied(source, copy, "body");
        Assert.AreEqual(source.IsLayoutDirty, copy.IsLayoutDirty, "A copy is as layout-dirty as its source.");
    }

    [TestMethod]
    public void Fixture_DeclaresEveryFieldOfEveryNodeType()
    {
        // The two fixtures together set every declared field of every node type of the text model: the known values in one, the
        // tokens of a file that the schema does not list in the other. A member added to a type is reported here by name.
        AssertFixtureDeclaresEverything([NewBody(false), NewBody(true)]);
    }

    [TestMethod]
    public void Comparison_NamesAFieldThatTheCopyDoesNotHold()
    {
        var source = new RunProperties { Bold = true, Language = "en-US" };
        var copy = new RunProperties { Bold = true };

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => AssertCopied(source, copy, "properties"));

        StringAssert.Contains(failure.Message, "RunProperties._language");
    }

    [TestMethod]
    public void Comparison_NamesAPreservedPayloadThatTheCopyLacks()
    {
        var source = new LineBreak();
        source.Preserved.Add(Marker("kept", PreservedAnchor.BeforeChild(0)));
        var copy = new LineBreak();

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => AssertCopied(source, copy, "break"));

        StringAssert.Contains(failure.Message, "preserved");
    }

    [TestMethod]
    public void Completeness_NamesAFieldThatNoFixtureSets()
    {
        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => AssertFixtureDeclaresEverything([new RunProperties()]));

        StringAssert.Contains(failure.Message, "RunProperties._size");
        StringAssert.Contains(failure.Message, "TextBody._paragraphs");
    }

    [TestMethod]
    public void EveryNodeTypeOfTheTextModel_IsCoveredByTheTests()
    {
        string[] names = [.. NodeTypes().Select(static type => type.Name).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(
            s_nodeTypeNames,
            names,
            "A new node type of the text model needs a clone and a place in the fixture.");
    }

    // ---- Detached, sharing nothing ----

    [TestMethod]
    public void BodyClone_IsDetachedAndSharesNoNodeWithTheSource()
    {
        TextBody source = NewBody(false);

        TextBody copy = source.Clone();

        ModelNode[] sourceNodes = [.. Descendants(source, true)];
        ModelNode[] copyNodes = [.. Descendants(copy, true)];
        Assert.AreEqual(sourceNodes.Length, copyNodes.Length, "The copy has a node for every node of the source.");
        Assert.IsGreaterThan(30, copyNodes.Length, "The fixture reaches the property sets of every level.");
        Assert.IsFalse(copyNodes.Any(node => sourceNodes.Any(other => ReferenceEquals(other, node))), "No node may be shared.");
        Assert.IsNull(copy.Parent);
        Assert.IsNull(copy.Presentation);
        Assert.IsNull(copy.Owner);
        foreach (ModelNode node in copyNodes.Skip(1))
        {
            Assert.IsTrue(copyNodes.Any(other => ReferenceEquals(other, node.Parent)), node.GetType().Name + " is owned by a node outside the copy.");
        }

        foreach (ModelNode node in sourceNodes.Skip(1))
        {
            Assert.IsTrue(sourceNodes.Any(other => ReferenceEquals(other, node.Parent)), node.GetType().Name + " lost its owner in the source.");
        }
    }

    [TestMethod]
    public void BodyClone_IsIndependent_EditingEitherSideChangesNothingInTheOther()
    {
        TextBody source = NewBody(false);
        TextBody pristine = source.Clone();
        TextBody copy = source.Clone();

        // Edit the copy everywhere: text, run properties, paragraph properties, body properties, list style, structure.
        Paragraph copied = copy.Paragraphs[0];
        var run = (Run)copied.Items[0];
        run.Text = "changed";
        run.Properties.Bold = null;
        copied.Properties.MarginLeft = null;
        copied.EndProperties.Italic = null;
        copied.Properties.DefaultRunProperties.Size = null;
        ((TextField)copied.Items[2]).CachedText = "99";
        copied.RemoveItemAt(1);
        copy.Properties.Rotation = null;
        copy.ListStyle.GetLevel(3)!.MarginLeft = null;
        copy.ListStyle.ClearLevel(4);
        copy.ListStyle.ClearDefaultLevel();
        copy.RemoveParagraphAt(1);
        copy.AddParagraph("more");

        AssertCopied(pristine, source, "source after editing the copy", checkFieldIds: false);

        // Edit the source, and the copy keeps what it was.
        TextBody before = copy.Clone();
        ((Run)source.Paragraphs[0].Items[0]).Text = "source changed";
        source.Paragraphs[0].Properties.Alignment = TextAlignment.Right;
        source.ListStyle.GetOrCreateLevel(0).Indent = Length.Zero;
        source.AddParagraph("third");

        AssertCopied(before, copy, "copy after editing the source", checkFieldIds: false);
        Assert.AreEqual("changed", ((Run)copy.Paragraphs[0].Items[0]).Text);
    }

    [TestMethod]
    public void BodyClone_OfABodyInAPresentation_ReadsOnlyAndIsNotPartOfIt()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        TextBody source = NewAttachedBody(presentation);
        source.Paragraphs[0].AppendRun("kept");
        source.AddParagraph("more");
        long version = presentation.Version;

        TextBody copy = source.Clone();

        Assert.AreEqual(version, presentation.Version, "A clone is a read and records nothing.");
        Assert.IsNull(copy.Presentation);
        Assert.AreEqual("kept", ((Run)copy.Paragraphs[0].Items[0]).Text);
        ((Run)copy.Paragraphs[0].Items[0]).Text = "edited copy";
        Assert.AreEqual(version, presentation.Version, "Editing the detached copy does not touch the presentation.");
        Assert.AreEqual("kept", ((Run)source.Paragraphs[0].Items[0]).Text);
    }

    [TestMethod]
    public void BodyClone_OfASingleEmptyParagraph_IsAnEmptyBodyWithOneParagraph()
    {
        var source = new TextBody();

        TextBody copy = source.Clone();

        Assert.HasCount(1, copy.Paragraphs);
        Assert.IsEmpty(copy.Paragraphs[0].Items);
        Assert.IsTrue(copy.ListStyle.IsEmpty);
        Assert.IsFalse(copy.IsLayoutDirty);
        Assert.AreNotSame(source.Paragraphs[0], copy.Paragraphs[0]);
    }

    // ---- Paragraph.Clone ----

    [TestMethod]
    public void ParagraphClone_CopiesEveryKindOfItemInOrder_AndCanBeInserted()
    {
        TextBody body = NewBody(false);
        Paragraph source = body.Paragraphs[0];

        Paragraph copy = source.Clone();

        AssertCopied(source, copy, "paragraph");
        Assert.IsNull(copy.Parent);
        Assert.IsNull(copy.Body);
        string[] kinds = [.. copy.Items.Select(static item => item.GetType().Name)];
        CollectionAssert.AreEqual(s_itemKinds, kinds);
        Assert.AreEqual(source.Items.Sum(static item => item.AgentLength), copy.Items.Sum(static item => item.AgentLength));

        body.AddParagraph(copy);

        Assert.AreSame(body, copy.Body);
        Assert.HasCount(3, body.Paragraphs);
        Assert.ThrowsExactly<InvalidOperationException>(() => body.AddParagraph(copy), "Once inserted the paragraph has an owner.");
    }

    [TestMethod]
    public void ParagraphClone_KeepsPreservedContentAtEveryAnchor_AndThenShiftsItsOwnAnchorsOnly()
    {
        var source = new Paragraph();
        source.AppendRun("a");
        source.AppendRun("b");
        source.AppendRun("c");
        source.Preserved.Add(Marker("m0", PreservedAnchor.BeforeChild(0)));
        source.Preserved.Add(Marker("m1", PreservedAnchor.AfterChild(0)));
        source.Preserved.Add(Marker("m2", PreservedAnchor.BeforeChild(1)));
        source.Preserved.Add(Marker("m3", PreservedAnchor.AfterChild(2)));
        source.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, MarkerNamespace, "flag", "true"));
        source.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            MarkerNamespace,
            "ext",
            "<x:ext xmlns:x=\"urn:example:clone\"/>",
            extensionUri: "{00000000-0000-0000-0000-000000000001}"));

        Paragraph copy = source.Clone();

        for (int gap = 0; gap <= 3; gap++)
        {
            CollectionAssert.AreEqual(source.Preserved.GetInGap(gap).ToArray(), copy.Preserved.GetInGap(gap).ToArray(), "Gap " + gap);
        }

        Assert.HasCount(1, copy.Preserved.GetOfKind(PreservedAnchorKind.Attributes));
        Assert.HasCount(1, copy.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList));
        Assert.HasCount(source.Preserved.Count, copy.Preserved);

        // Inserting an item into the copy moves the anchors of the copy, not those of the source.
        copy.InsertItem(0, new Run("z"));
        Assert.HasCount(1, source.Preserved.GetAt(PreservedAnchor.BeforeChild(0)));
        Assert.IsEmpty(copy.Preserved.GetAt(PreservedAnchor.BeforeChild(0)), "The copy's payload moved behind the new first item.");
        Assert.HasCount(1, copy.Preserved.GetAt(PreservedAnchor.BeforeChild(1)));
    }

    [TestMethod]
    public void ParagraphClone_ReusesTheFormattingCopyOfSplitsAndEmptyReplacements()
    {
        TextBody body = NewBody(false);
        Paragraph source = body.Paragraphs[0];

        Paragraph empty = source.CreateEmptyWithSameFormatting();
        Paragraph copy = source.Clone();

        Assert.AreEqual(source.Properties.MarginLeft, empty.Properties.MarginLeft);
        Assert.AreEqual(empty.Properties.MarginLeft, copy.Properties.MarginLeft);
        Assert.AreEqual(empty.EndProperties.Size, copy.EndProperties.Size);
        Assert.IsEmpty(empty.Items);
        Assert.IsNotEmpty(copy.Items);
    }

    // ---- Fields get new identifiers (FR-TXT-011) ----

    [TestMethod]
    public void Fields_OfACopy_HaveNoIdentifierWhileDetached_AndTheNextOneOfThePresentationOnceInserted()
    {
        (Guid[] originals, Guid[] detached, Guid[] copies) = CloneFields(s_seed);

        CollectionAssert.AreEqual(new[] { GuidIdAllocator.CreateNameBased(s_seed, "field:1"), GuidIdAllocator.CreateNameBased(s_seed, "field:2") }, originals);
        CollectionAssert.AreEqual(new[] { Guid.Empty, Guid.Empty }, detached, "A detached copy reports no GUID, like a detached field that was created through the API.");
        CollectionAssert.AreEqual(
            new[] { GuidIdAllocator.CreateNameBased(s_seed, "field:3"), GuidIdAllocator.CreateNameBased(s_seed, "field:4") },
            copies,
            "The copy gets the next GUIDs of the generator in document order, never the GUIDs of the fields it copies.");
        Assert.IsFalse(copies.Intersect(originals).Any());
    }

    [TestMethod]
    public void Fields_OfACopy_GetTheSameIdentifiersInTwoPresentationsWithTheSameSeed()
    {
        (_, _, Guid[] first) = CloneFields(s_seed);
        (_, _, Guid[] second) = CloneFields(s_seed);
        (_, _, Guid[] other) = CloneFields(new Guid("11111111-2222-3333-4444-555555555555"));

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreNotEqual(first, other);
    }

    [TestMethod]
    public void Fields_ReadFromAFile_AreNotCopiedWithTheirGuid()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        TextBody body = NewAttachedBody(presentation);
        var fromFile = new TextField(s_fileId, FieldType.SlideNumber);
        body.Paragraphs[0].InsertItem(0, fromFile);
        Assert.AreEqual(s_fileId, fromFile.Id);

        TextBody copy = body.Clone();
        var copied = (TextField)copy.Paragraphs[0].Items[0];

        Assert.IsFalse(copied.HasId);
        Assert.AreEqual(Guid.Empty, copied.Id);

        // The copy goes into a second presentation and takes that presentation's generator.
        var other = Presentation.Create(new CreateOptions { IdSeed = new Guid("0f0e0d0c-0b0a-4908-8706-050403020100") });
        TextBody target = NewAttachedBody(other);
        target.AddParagraph(copy.Paragraphs[0].Clone());
        var inserted = (TextField)target.Paragraphs[1].Items[0];

        Assert.AreEqual(GuidIdAllocator.CreateNameBased(new Guid("0f0e0d0c-0b0a-4908-8706-050403020100"), "field:1"), inserted.Id);
        Assert.AreNotEqual(s_fileId, inserted.Id);
    }

    // ---- Relationship IDs of preserved payloads (T01.05.02) ----

    [TestMethod]
    public void BodyClone_WithoutAMap_SharesTheImmutablePayloads()
    {
        TextBody source = NewBody(false);

        TextBody copy = source.Clone();

        PreservedInline sourceItem = source.Paragraphs[0].Items.OfType<PreservedInline>().Single();
        PreservedInline copyItem = copy.Paragraphs[0].Items.OfType<PreservedInline>().Single();
        Assert.AreSame(sourceItem.Payload, copyItem.Payload);
        Assert.AreSame(source.Paragraphs[0].Items.OfType<MathItem>().Single().Xml, copy.Paragraphs[0].Items.OfType<MathItem>().Single().Xml);
    }

    [TestMethod]
    public void BodyClone_WithARelationshipMap_RewritesTheRecordedPlacesOfEveryPayload_AndLeavesTheSourceAlone()
    {
        TextBody source = NewBody(false);
        var map = new TextCloneMap(relationshipId: static id => id == "rId5" ? "rId77" : null);

        TextBody copy = source.Clone(map);

        ModelNode[] sourceNodes = [.. Descendants(source, false)];
        ModelNode[] copyNodes = [.. Descendants(copy, false)];
        Assert.AreEqual(sourceNodes.Length, copyNodes.Length);
        int payloads = 0;
        for (int i = 0; i < sourceNodes.Length; i++)
        {
            PreservedPayload[] before = PayloadsOf(sourceNodes[i]);
            PreservedPayload[] after = PayloadsOf(copyNodes[i]);
            Assert.HasCount(before.Length, after, sourceNodes[i].GetType().Name + " keeps its payloads.");
            for (int p = 0; p < before.Length; p++)
            {
                payloads++;
                AssertRemapped(before[p], after[p], sourceNodes[i].GetType().Name);
                Assert.AreEqual(before[p].Anchor, after[p].Anchor);
            }
        }

        Assert.IsGreaterThan(30, payloads, "The fixture carries a payload on every node.");
        AssertRemapped(
            source.Paragraphs[0].Items.OfType<PreservedInline>().Single().Payload,
            copy.Paragraphs[0].Items.OfType<PreservedInline>().Single().Payload,
            "PreservedInline.Payload");
        AssertRemapped(
            source.Paragraphs[0].Items.OfType<MathItem>().Single().Xml!,
            copy.Paragraphs[0].Items.OfType<MathItem>().Single().Xml!,
            "MathItem.Xml");
    }

    [TestMethod]
    public void BodyClone_WithAMapThatChangesNothing_SharesEveryPayload()
    {
        TextBody source = NewBody(false);
        var map = new TextCloneMap(relationshipId: static _ => null);

        TextBody copy = source.Clone(map);

        AssertCopied(source, copy, "body");
    }

    // ---- Hyperlinks that jump to slides (FR-DOM-225) ----

    [TestMethod]
    public void BodyClone_WithoutAMap_KeepsEveryHyperlinkTarget()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide first = AddSlide(presentation);
        TextBody source = NewBody(false);
        SetHyperlinks(source, first, first);

        TextBody copy = source.Clone();

        foreach (RunProperties properties in Descendants(copy, false).OfType<RunProperties>())
        {
            Assert.AreSame(first, properties.ClickHyperlink!.TargetSlide);
            Assert.AreSame(first, properties.HoverHyperlink!.TargetSlide);
            Assert.AreEqual("go", properties.ClickHyperlink.Tooltip);
        }

        AssertCopied(source, copy, "body");
    }

    [TestMethod]
    public void BodyClone_WithATargetMap_PointsEveryRunPropertySetAtTheCounterpart_OrDoesNothingWithoutOne()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        Slide third = AddSlide(presentation);
        TextBody source = NewBody(false);
        SetHyperlinks(source, first, third);
        var map = new TextCloneMap(target: node => ReferenceEquals(node, first) ? second : null);

        TextBody copy = source.Clone(map);

        RunProperties[] copied = [.. Descendants(copy, false).OfType<RunProperties>()];
        RunProperties[] originals = [.. Descendants(source, false).OfType<RunProperties>()];
        Assert.IsGreaterThan(9, copied.Length, "Runs, breaks, fields, end marks, default run properties of paragraphs, of levels and of a field's paragraph properties.");
        Assert.HasCount(originals.Length, copied);
        Hyperlink expectedClick = Hyperlink.ToSlide(second) with { Tooltip = "go", TargetFrame = "_self", History = false, HighlightClick = true };
        foreach (RunProperties properties in copied)
        {
            Assert.AreEqual(expectedClick, properties.ClickHyperlink, "A link to a slide with a counterpart points at it and keeps its other values.");
            Assert.AreSame(Hyperlink.None, properties.HoverHyperlink, "A link to a slide without a counterpart does nothing.");
        }

        foreach (RunProperties properties in originals)
        {
            Assert.AreSame(first, properties.ClickHyperlink!.TargetSlide, "The source keeps its links.");
            Assert.AreSame(third, properties.HoverHyperlink!.TargetSlide);
        }
    }

    [TestMethod]
    public void BodyClone_WithATargetMap_KeepsLinksThatAreNotSlideJumps()
    {
        var source = new TextBody();
        var url = Hyperlink.ToUrl("https://example.com/a");
        Run run = source.Paragraphs[0].AppendRun("x");
        run.Properties.ClickHyperlink = url;
        run.Properties.HoverHyperlink = Hyperlink.NextSlide;
        var map = new TextCloneMap(target: static _ => throw new InvalidOperationException("Only slide and custom-show targets are mapped."));

        TextBody copy = source.Clone(map);

        var copied = (Run)copy.Paragraphs[0].Items[0];
        Assert.AreSame(url, copied.Properties.ClickHyperlink);
        Assert.AreSame(Hyperlink.NextSlide, copied.Properties.HoverHyperlink);
    }

    // ---- Picture bullets (T11.29.01) ----

    [TestMethod]
    public void BodyClone_WithoutAnImageMap_KeepsThePictureBulletsImage()
    {
        TextBody source = NewBody(false);

        TextBody copy = source.Clone();

        var bullet = (Bullet.Picture)copy.ListStyle.GetLevel(3)!.Bullet!;
        Assert.AreEqual(s_bulletImage, bullet.Image);
        AssertCopied(source, copy, "body");
    }

    [TestMethod]
    public void BodyClone_WithAnImageMap_DrawsTheMappedImage_InEveryPlaceOfAPictureBullet_AndLeavesTheSourceAlone()
    {
        TextBody source = NewBody(false);
        source.Paragraphs[0].Properties.Bullet = new Bullet.Picture(s_bulletImage);
        var field = (TextField)source.Paragraphs[0].Items.OfType<TextField>().Single();
        field.ParagraphProperties!.Bullet = new Bullet.Picture(s_bulletImage);
        var map = new TextCloneMap(image: static image => image == s_bulletImage ? s_otherImage : null);

        TextBody copy = source.Clone(map);

        Assert.AreEqual(s_otherImage, ((Bullet.Picture)copy.ListStyle.GetLevel(3)!.Bullet!).Image);
        Assert.AreEqual(s_otherImage, ((Bullet.Picture)copy.Paragraphs[0].Properties.Bullet!).Image);
        Assert.AreEqual(s_otherImage, ((Bullet.Picture)copy.Paragraphs[0].Items.OfType<TextField>().Single().ParagraphProperties!.Bullet!).Image);
        Assert.AreEqual(s_bulletImage, ((Bullet.Picture)source.ListStyle.GetLevel(3)!.Bullet!).Image, "The source keeps its image.");
        Assert.IsInstanceOfType<Bullet.Character>(copy.ListStyle.GetLevel(2)!.Bullet, "Other bullets are not touched by the image map.");
    }

    [TestMethod]
    public void BodyClone_WithAnImageMapThatHasNoCounterpart_DeclaresNoBulletInTheCopy()
    {
        TextBody source = NewBody(false);
        var map = new TextCloneMap(image: static _ => null);

        TextBody copy = source.Clone(map);

        Assert.IsNull(copy.ListStyle.GetLevel(3)!.Bullet);
        Assert.IsNotNull(source.ListStyle.GetLevel(3)!.Bullet);
    }

    // ---- ListStyle and the body properties ----

    [TestMethod]
    public void ListStyleClone_CopiesTheDefaultLevelEveryLevelAndItsPreservedContent()
    {
        TextBody body = NewBody(false);
        Assert.IsFalse(body.ListStyle.IsEmpty);

        ListStyle copy = body.ListStyle.Clone(null);

        AssertCopied(body.ListStyle, copy, "list style");
        Assert.IsNull(copy.Parent);
        for (int level = 0; level < 9; level++)
        {
            Assert.IsNotNull(copy.GetLevel(level), "Level " + level + " is declared by the fixture.");
            Assert.AreNotSame(body.ListStyle.GetLevel(level), copy.GetLevel(level));
        }
    }

    [TestMethod]
    public void BodyPropertiesClone_KeepsUnknownTokensOfAFile()
    {
        TextBody source = NewBody(true);

        TextBody copy = source.Clone();

        Assert.AreEqual("futureOverflow", copy.Properties.VerticalOverflowRawToken);
        Assert.AreEqual(TextVerticalOverflow.Unknown, copy.Properties.VerticalOverflow);
        Assert.AreEqual("futureWarp", copy.Properties.Warp!.RawToken);
        Assert.AreEqual(TextWarpPreset.Unknown, copy.Properties.Warp.Preset);
        Assert.AreEqual(new Length(-100), copy.Properties.InsetLeft, "A negative inset of a file is kept.");
    }

    // ---- Fixtures ----

    // A body that declares every member of every node type of the text model, with two paragraphs. With tokens it declares the values
    // that the schema does not list (kept with their raw tokens) in place of the schema members, and is clean; without, it is dirty.
    private static readonly ImageReference s_bulletImage = new(BlobId.Compute("bullet bytes"u8), "image/png", "/ppt/media/image1.png");
    private static readonly ImageReference s_otherImage = new(BlobId.Compute("other bytes"u8), "image/png", "/ppt/media/image2.png");

    private static GeometryGuide WarpGuide()
    {
        return new GeometryGuide("adj", GuideFormula.Parse("val 5000", "adj"));
    }

    private static TextBody NewBody(bool tokens)
    {
        var body = new TextBody();
        DeclareBodyProperties(body.Properties, tokens);
        DeclareParagraphProperties(body.ListStyle.GetOrCreateDefaultLevel(), tokens);
        for (int level = 0; level < 9; level++)
        {
            DeclareParagraphProperties(body.ListStyle.GetOrCreateLevel(level), tokens);
        }

        body.ListStyle.GetOrCreateLevel(3).Bullet = new Bullet.Picture(s_bulletImage);

        Paragraph first = body.Paragraphs[0];
        DeclareParagraphProperties(first.Properties, tokens);
        DeclareRunProperties(first.EndProperties, tokens);
        first.AppendRun("Hello", NewRunProperties(tokens));
        first.AppendLineBreak(NewRunProperties(tokens));
        TextField field = tokens ? new TextField(FieldType.SlideNumber) : new TextField(s_fileId, FieldType.SlideNumber);
        field.CachedText = "7";
        DeclareRunProperties(field.Properties, tokens);
        var fieldParagraph = new ParagraphProperties();
        DeclareParagraphProperties(fieldParagraph, tokens);
        field.SetParagraphProperties(fieldParagraph);
        first.InsertItem(2, field);
        first.InsertItem(3, tokens ? MathItem.FromContent(new MathZone()) : new MathItem(MathPayload()));
        first.InsertItem(4, new PreservedInline(Marker("inline", PreservedAnchor.BeforeChild(0))));
        first.AppendRun(" tail", NewRunProperties(tokens));
        _ = body.AddParagraph("second");

        // Every node of the text model carries a payload; the items of a paragraph are kept as they were added.
        int number = 0;
        foreach (ModelNode node in Descendants(body, false))
        {
            node.Preserved.Add(Marker("n" + number.ToString(System.Globalization.CultureInfo.InvariantCulture), PreservedAnchor.BeforeChild(number % 4)));
            number++;
        }

        if (tokens)
        {
            body.MarkLayoutClean();
        }

        // A range was made from the body, which the copy must not know.
        _ = body.GetRange(0, 0);
        return body;
    }

    private static RunProperties NewRunProperties(bool tokens)
    {
        var properties = new RunProperties();
        DeclareRunProperties(properties, tokens);
        return properties;
    }

    private static void DeclareRunProperties(RunProperties properties, bool tokens)
    {
        properties.Size = Length.FromPoints(18);
        properties.Bold = true;
        properties.Italic = false;
        if (tokens)
        {
            properties.SetUnknownUnderline("futureUnderline");
            properties.SetUnknownStrike("futureStrike");
            properties.SetUnknownCaps("futureCaps");
        }
        else
        {
            properties.Underline = TextUnderline.Single;
            properties.Strike = TextStrike.Single;
            properties.Caps = TextCaps.Small;
        }

        properties.Spacing = Length.FromPoints(1);
        properties.KerningMinSize = Length.FromPoints(12);
        properties.Baseline = Ratio.FromPercent(30);
        properties.Language = "en-US";
        properties.AlternateLanguage = "de-DE";
        properties.Kumimoji = true;
        properties.NormalizeHeight = false;
        properties.NoProof = true;
        properties.Dirty = false;
        properties.SpellingError = true;
        properties.SmartTagClean = false;
        properties.SmartTagId = 7;
        properties.Bookmark = "mark";
        properties.Latin = new TextFont("Calibri");
        properties.EastAsian = new TextFont("+mn-ea");
        properties.ComplexScript = new TextFont("Arial");
        properties.Symbol = new TextFont("Wingdings");
        properties.Highlight = ColorSpec.FromHex("FFFF00");
        properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/click");
        properties.HoverHyperlink = Hyperlink.NextSlide;
        properties.RightToLeft = true;
        properties.Fill = Fill.Solid(ColorSpec.FromHex("112233"));
        properties.Outline = new LineProperties(new Length(9_525), fill: Fill.Solid(ColorSpec.FromHex("445566")));
        properties.Effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("FF8800"), new Length(63_500)));
        properties.UnderlineLine = new UnderlineLine.Explicit(new LineProperties(new Length(12_700)));
        properties.UnderlineFill = new UnderlineFill.Explicit(Fill.Solid(ColorSpec.FromHex("778899")));
        properties.SetFormattingDetails(new PowerSharp.Formats.Pptx.Text.RunFormattingDetails(FillReadDetails.Empty));
    }

    private static void DeclareParagraphProperties(ParagraphProperties properties, bool tokens)
    {
        properties.Level = 2;
        properties.MarginLeft = new Length(228_600);
        properties.MarginRight = new Length(114_300);
        properties.Indent = new Length(-171_450);
        properties.RightToLeft = true;
        properties.EastAsianLineBreak = false;
        properties.LatinLineBreak = true;
        properties.HangingPunctuation = true;
        properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90));
        properties.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(6));
        properties.SpaceAfter = TextSpacing.FromPercent(Ratio.Zero);
        properties.BulletColor = new BulletColor.Explicit(ColorSpec.FromHex("FF0000"));
        properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(80));
        properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings"));
        properties.AddTabStop(new TabStop(new Length(457_200), TabAlignment.Center));
        properties.AddTabStop(new TabStop(new Length(914_400), TabAlignment.Left));
        if (tokens)
        {
            properties.SetAlignmentToken("futureAlignment");
            properties.SetFontAlignmentToken("futureFontAlignment");
            properties.LoadDefaultTabSize(new Length(-914_400));
            properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
        }
        else
        {
            properties.Alignment = TextAlignment.Center;
            properties.FontAlignment = FontAlignment.Baseline;
            properties.DefaultTabSize = new Length(914_400);
            properties.Bullet = new Bullet.Character("\u2022");
        }

        DeclareRunProperties(properties.DefaultRunProperties, tokens);
    }

    private static void DeclareBodyProperties(TextBodyProperties properties, bool tokens)
    {
        properties.Rotation = new Angle(5_400_000);
        properties.SpaceFirstLastParagraph = true;
        properties.ColumnCount = 2;
        properties.ColumnSpacing = new Length(1_000);
        properties.RightToLeftColumns = true;
        properties.FromWordArt = true;
        properties.AnchorCenter = true;
        properties.ForceAntialias = true;
        properties.Upright = true;
        properties.CompatibleLineSpacing = true;
        properties.Scene3D = new Scene3D(new Camera3D(PresetCamera.PerspectiveFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
        properties.Text3D = new Text3DSpec.Flat(new Length(635));
        properties.SetThreeDDetails(ThreeDReadDetails.Empty, ThreeDReadDetails.Empty);
        if (tokens)
        {
            properties.SetVerticalOverflowToken("futureOverflow");
            properties.SetHorizontalOverflowToken("futureHorizontal");
            properties.SetVerticalTypeToken("futureVertical");
            properties.SetWrapToken("futureWrap");
            properties.SetAnchorToken("futureAnchor");
            properties.Warp = TextWarp.FromToken("futureWarp", [WarpGuide()]);
            properties.LoadInsets(new Length(-100), new Length(10), new Length(20), new Length(30));
            properties.Autofit = new Autofit.Shape();
        }
        else
        {
            properties.VerticalOverflow = TextVerticalOverflow.Ellipsis;
            properties.HorizontalOverflow = TextHorizontalOverflow.Clip;
            properties.VerticalType = VerticalTextKind.Vertical;
            properties.Wrap = TextWrapping.Square;
            properties.Anchor = TextAnchor.Center;
            properties.Warp = new TextWarp(TextWarpPreset.ArchUp, [WarpGuide()]);
            properties.InsetLeft = new Length(91_440);
            properties.InsetTop = new Length(45_720);
            properties.InsetRight = new Length(91_441);
            properties.InsetBottom = new Length(45_721);
            properties.Autofit = new Autofit.Normal(Ratio.FromPercent(92.5), Ratio.FromPercent(10));
        }
    }

    private static PreservedPayload MathPayload()
    {
        string text = "<a14:m xmlns:a14=\"" + MathNamespace + "\" xmlns:r=\"" + RelationshipNamespace + "\" r:id=\"rId5\"><m:oMath xmlns:m=\"urn:m\">rId5</m:oMath></a14:m>";
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            MathNamespace,
            "m",
            text,
            "a14",
            relationshipReferences: [Reference(text)]);
    }

    // An element with a relationship ID in an attribute and the same string in its text, so that a rewrite that searched the text would
    // change both.
    private static PreservedPayload Marker(string name, PreservedAnchor anchor)
    {
        string text = "<x:" + name + " xmlns:x=\"" + MarkerNamespace + "\" xmlns:r=\"" + RelationshipNamespace + "\" r:id=\"rId5\">rId5</x:" + name + ">";
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            anchor,
            MarkerNamespace,
            name,
            text,
            "x",
            relationshipReferences: [Reference(text)]);
    }

    private static PreservedRelationshipReference Reference(string text)
    {
        const string Attribute = "r:id=\"";
        return new PreservedRelationshipReference("r:id", text.IndexOf(Attribute, StringComparison.Ordinal) + Attribute.Length, 4);
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // Gives every run property set of the body a click link to <paramref name="click"/> and a hover link to <paramref name="hover"/>.
    private static void SetHyperlinks(TextBody body, Slide click, Slide hover)
    {
        foreach (RunProperties properties in Descendants(body, false).OfType<RunProperties>())
        {
            properties.ClickHyperlink = Hyperlink.ToSlide(click) with { Tooltip = "go", TargetFrame = "_self", History = false, HighlightClick = true };
            properties.HoverHyperlink = Hyperlink.ToSlide(hover);
        }
    }

    private static (Guid[] Originals, Guid[] Detached, Guid[] Copies) CloneFields(Guid seed)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = seed });
        TextBody body = NewAttachedBody(presentation);
        Paragraph paragraph = body.Paragraphs[0];
        TextField slideNumber = paragraph.AppendField(FieldType.SlideNumber);
        TextField date = paragraph.AppendField(FieldType.DateTime);
        Guid[] originals = [slideNumber.Id, date.Id];

        Paragraph copy = paragraph.Clone();
        TextField[] copiedFields = [.. copy.Items.OfType<TextField>()];
        Assert.HasCount(2, copiedFields);
        Assert.IsFalse(copiedFields.Any(static field => field.HasId));
        Guid[] detached = [.. copiedFields.Select(static field => field.Id)];

        body.AddParagraph(copy);
        Guid[] copies = [.. copiedFields.Select(static field => field.Id)];
        return (originals, detached, copies);
    }

    private static TextBody NewAttachedBody(Presentation presentation)
    {
        var hosts = new TextHostCollection(presentation);
        TextHost host = hosts.Add(new TextHost());
        var body = new TextBody();
        host.SetBody(body);
        body.MarkLayoutClean();
        return body;
    }

    // ---- Reflection over the declared fields of the text model ----

    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    // The node types whose declared fields a clone has to cover: the model nodes of PowerSharp.RichText and the math item, which is an
    // inline item declared in PowerSharp.Equations. MasterTextStyles is not part of a text body; the cloner of masters copies it.
    // TextQuery is what a lookup of effective values is made for: it lives during the lookup, is never attached to a body and never cloned.
    private static IEnumerable<Type> NodeTypes()
    {
        return typeof(TextBody).Assembly.GetTypes()
            .Where(static type => typeof(ModelNode).IsAssignableFrom(type) && !type.IsAbstract && !type.IsNested
                && (type.Namespace == "PowerSharp.RichText" || type == typeof(MathItem))
                && type != typeof(MasterTextStyles) && type != typeof(PowerSharp.RichText.TextQuery))
            .OrderBy(static type => type.Name, StringComparer.Ordinal);
    }

    // The declared values of a type: its fields, but the run properties keep theirs in one packed struct, whose members are the values.
    private static IEnumerable<DeclaredValue> ValuesOf(Type type)
    {
        foreach (FieldInfo field in FieldsOf(type))
        {
            if (field.FieldType.Name != "PropertyBag")
            {
                yield return new DeclaredValue(field.DeclaringType!.Name + "." + field.Name, field.FieldType, field, field.GetValue);
                continue;
            }

            foreach (PropertyInfo property in field.FieldType.GetProperties(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                string name = field.DeclaringType!.Name + "._" + char.ToLowerInvariant(property.Name[0]) + property.Name[1..];
                yield return new DeclaredValue(name, property.PropertyType, field, node => property.GetValue(field.GetValue(node)));
            }
        }
    }

    private static IEnumerable<FieldInfo> FieldsOf(Type type)
    {
        for (Type? current = type; current is not null && current != typeof(ModelNode); current = current.BaseType)
        {
            foreach (FieldInfo field in current.GetFields(Declared))
            {
                yield return field;
            }
        }
    }

    private static IEnumerable<ModelNode> Children(ModelNode node)
    {
        foreach (FieldInfo field in FieldsOf(node.GetType()))
        {
            object? value = field.GetValue(node);
            if (value is ModelNode child)
            {
                yield return child;
            }
            else if (value is IEnumerable items and not string)
            {
                foreach (object? item in items)
                {
                    if (item is ModelNode element)
                    {
                        yield return element;
                    }
                }
            }
        }
    }

    // The nodes of a subtree, the root first, in a fixed order. The nodes of the math model are entered only when asked for.
    private static IEnumerable<ModelNode> Descendants(ModelNode root, bool intoMath)
    {
        var seen = new HashSet<ModelNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<ModelNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            ModelNode node = pending.Pop();
            if (!seen.Add(node))
            {
                continue;
            }

            if (!intoMath && IsMathModel(node))
            {
                continue;
            }

            yield return node;
            foreach (ModelNode child in Children(node).Reverse())
            {
                pending.Push(child);
            }
        }
    }

    // The nodes of the math model (PowerSharp.Equations) have their own clone and tests; a math item holds one as its content.
    private static bool IsMathModel(ModelNode node)
    {
        return node is MathContent or MathNode;
    }

    private static PreservedPayload[] PayloadsOf(ModelNode node)
    {
        return node.HasPreserved ? [.. node.Preserved] : [];
    }

    private static bool IsPopulated(Type type, object? value)
    {
        if (value is null)
        {
            return false;
        }

        if (Nullable.GetUnderlyingType(type) is not null || !type.IsValueType)
        {
            return true;
        }

        return !value.Equals(Activator.CreateInstance(type));
    }

    private static void AssertFixtureDeclaresEverything(IEnumerable<ModelNode> roots)
    {
        var populated = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModelNode root in roots)
        {
            foreach (ModelNode node in Descendants(root, false))
            {
                foreach (DeclaredValue declared in ValuesOf(node.GetType()))
                {
                    if (IsPopulated(declared.Type, declared.Get(node)))
                    {
                        _ = populated.Add(declared.Name);
                    }
                }
            }
        }

        string[] missing =
        [
            .. NodeTypes()
                .SelectMany(static type => ValuesOf(type))
                .Select(static declared => declared.Name)
                .Where(name => !populated.Contains(name))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
        Assert.IsEmpty(
            missing,
            "No fixture sets these declared fields, so a clone that forgets them would go unnoticed. Set them in NewBody and copy them in the clone: "
            + string.Join(", ", missing));
    }

    // Checks that a copy holds every declared value of its source in a node of its own, field by field over the declared state of the
    // types: nodes are compared recursively and must be different objects; collections element by element; values by equality.
    private static void AssertCopied(ModelNode source, ModelNode copy, string path, bool checkFieldIds = true)
    {
        Assert.AreNotSame(source, copy, path + ": the node is shared between the source and the copy.");
        Assert.AreEqual(source.GetType(), copy.GetType(), path + ": the copy has another type.");
        AssertPreservedCopied(source, copy, path);
        if (IsMathModel(source))
        {
            return;
        }

        foreach (DeclaredValue declared in ValuesOf(source.GetType()))
        {
            FieldInfo field = declared.Field;
            string where = path + "/" + declared.Name;
            object? sourceValue = declared.Get(source);
            object? copyValue = declared.Get(copy);
            if (field.DeclaringType == typeof(TextBody) && field.Name == "_rangeMark")
            {
                // The mark of the ranges of a body belongs to that body: a range of the source must not fit the copy.
                Assert.IsFalse(sourceValue is not null && ReferenceEquals(sourceValue, copyValue), where + ": the mark is shared.");
                continue;
            }

            if (field.DeclaringType == typeof(TextField) && field.Name == "_id")
            {
                if (checkFieldIds)
                {
                    Assert.IsNull(copyValue, where + ": a copied field gets a new identifier, not the one of its source.");
                }

                continue;
            }

            AssertValueCopied(sourceValue, copyValue, where, checkFieldIds);
        }
    }

    private static void AssertValueCopied(object? sourceValue, object? copyValue, string where, bool checkFieldIds)
    {
        if (sourceValue is null)
        {
            Assert.IsNull(copyValue, where + ": the copy declares a value that the source does not.");
            return;
        }

        Assert.IsNotNull(copyValue, where + ": the copy does not hold the value " + sourceValue + " of the source.");
        if (sourceValue is ModelNode sourceNode)
        {
            AssertCopied(sourceNode, (ModelNode)copyValue, where, checkFieldIds);
            return;
        }

        if (sourceValue is IEnumerable sourceItems and not string)
        {
            List<object?> expected = [.. sourceItems.Cast<object?>()];
            List<object?> actual = [.. ((IEnumerable)copyValue).Cast<object?>()];
            Assert.HasCount(expected.Count, actual, where + ": the copy has another number of elements.");
            for (int i = 0; i < expected.Count; i++)
            {
                AssertValueCopied(expected[i], actual[i], where + "[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", checkFieldIds);
            }

            return;
        }

        Assert.IsTrue(
            Equals(sourceValue, copyValue) || ReferenceEquals(sourceValue, copyValue),
            where + ": the copy holds " + copyValue + " where the source holds " + sourceValue + ".");
    }

    private static void AssertPreservedCopied(ModelNode source, ModelNode copy, string path)
    {
        PreservedPayload[] expected = PayloadsOf(source);
        PreservedPayload[] actual = PayloadsOf(copy);
        Assert.HasCount(expected.Length, actual, path + ": the copy has another number of preserved payloads.");
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Anchor, actual[i].Anchor, path + ": preserved payload " + i + " moved.");
            Assert.AreSame(expected[i], actual[i], path + ": preserved payload " + i + " is not the immutable payload of the source.");
        }
    }

    private static void AssertRemapped(PreservedPayload before, PreservedPayload after, string where)
    {
        Assert.AreNotSame(before, after, where + ": a payload with a mapped reference is a new payload.");
        StringAssert.Contains(before.Text, "r:id=\"rId5\"", where);
        StringAssert.Contains(after.Text, "r:id=\"rId77\"", where);
        StringAssert.Contains(after.Text, ">rId5</", where + ": the same string in element text is not a reference.");
        Assert.AreEqual(before.Text!.Replace("r:id=\"rId5\"", "r:id=\"rId77\"", StringComparison.Ordinal), after.Text, where);
        Assert.HasCount(1, after.RelationshipReferences);
        Assert.AreEqual("rId77", after.GetRelationshipId(after.RelationshipReferences[0]), where);
        Assert.AreEqual(before.LocalName, after.LocalName);
        Assert.AreEqual(before.NamespaceUri, after.NamespaceUri);
        Assert.AreEqual(before.Kind, after.Kind);
    }

    // ---- Hosts, so that a body belongs to a presentation and its mutations are versioned ----

    private sealed class TextHost : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    private sealed class TextHostCollection : ModelCollection<TextHost>
    {
        public TextHostCollection(Presentation owner)
            : base(owner)
        {
        }

        public TextHost Add(TextHost host)
        {
            AttachLast(host);
            return host;
        }
    }

    private sealed record DeclaredValue(string Name, Type Type, FieldInfo Field, Func<object, object?> Get);
}
