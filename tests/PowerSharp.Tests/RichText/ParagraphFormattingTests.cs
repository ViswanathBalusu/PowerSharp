// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the property sets that a <see cref="Paragraph"/> and a <see cref="TextBody"/> own and of the formatting that a
/// new or replacement paragraph takes from its neighbour: <c>Properties</c>, <c>EndProperties</c>, <c>Level</c>, the body
/// <c>Properties</c>, one version increment per change, the layout-dirty flag and independent copies (T11.01.02, FR-TXT-001,
/// FR-TXT-002, FR-TXT-014, FR-TXT-041, FR-TXT-240, spec 11 section 3.2 invariants 1 and 7).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-001")]
[Requirement("FR-TXT-002")]
[Requirement("FR-TXT-014")]
[Requirement("FR-TXT-041")]
[Requirement("FR-TXT-240")]
public sealed class ParagraphFormattingTests
{
    private const string MainNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    // ---- Fixtures ----

    /// <summary>Returns a body held by a node of a presentation, with <paramref name="count"/> paragraphs and not layout-dirty.</summary>
    private static (Presentation Presentation, TextBody Body, Paragraph[] Paragraphs) NewBodyWith(int count)
    {
        var presentation = new Presentation();
        var hosts = new TextHostCollection(presentation);
        TextHost host = hosts.Add(new TextHost());
        var body = new TextBody();
        host.SetBody(body);
        for (int i = 1; i < count; i++)
        {
            body.AddParagraph();
        }

        body.MarkLayoutClean();
        return (presentation, body, [.. body.Paragraphs]);
    }

    private static PreservedPayload Payload(string name)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), MainNamespace, name, "<a:" + name + " xmlns:a=\"" + MainNamespace + "\"/>", "a");
    }

    private static TabStop Tab(long emu)
    {
        return new TabStop(new Length(emu), TabAlignment.Left);
    }

    /// <summary>Declares a value in every group of the paragraph's two property sets, so that a copy that misses one shows.</summary>
    private static void Format(Paragraph paragraph, TextAlignment alignment, bool bold)
    {
        ParagraphProperties properties = paragraph.Properties;
        properties.Level = 2;
        properties.Alignment = alignment;
        properties.MarginLeft = Length.FromPoints(18);
        properties.Indent = Length.FromPoints(-9);
        properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90));
        properties.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(6));
        properties.RightToLeft = true;
        properties.Bullet = new Bullet.Character("•");
        properties.BulletColor = new BulletColor.FollowText();
        properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(80));
        properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings"));
        properties.AddTabStop(Tab(100));
        properties.AddTabStop(Tab(200));
        properties.DefaultRunProperties.Italic = true;
        properties.Preserved.Add(Payload("extLst"));
        paragraph.EndProperties.Bold = bold;
        paragraph.EndProperties.Preserved.Add(Payload("endExt"));
    }

    private static void AssertFormatMatches(Paragraph expected, Paragraph actual)
    {
        ParagraphProperties e = expected.Properties;
        ParagraphProperties a = actual.Properties;
        Assert.AreEqual(e.Level, a.Level);
        Assert.AreEqual(e.Alignment, a.Alignment);
        Assert.AreEqual(e.AlignmentRawToken, a.AlignmentRawToken);
        Assert.AreEqual(e.MarginLeft, a.MarginLeft);
        Assert.AreEqual(e.Indent, a.Indent);
        Assert.AreEqual(e.LineSpacing, a.LineSpacing);
        Assert.AreEqual(e.SpaceBefore, a.SpaceBefore);
        Assert.AreEqual(e.RightToLeft, a.RightToLeft);
        Assert.AreEqual(e.Bullet, a.Bullet);
        Assert.AreEqual(e.BulletColor, a.BulletColor);
        Assert.AreEqual(e.BulletSize, a.BulletSize);
        Assert.AreEqual(e.BulletFont, a.BulletFont);
        CollectionAssert.AreEqual(e.TabStops?.ToArray(), a.TabStops?.ToArray());
        Assert.AreEqual(e.DefaultRunProperties.Italic, a.DefaultRunProperties.Italic);
        Assert.AreEqual(expected.EndProperties.Bold, actual.EndProperties.Bold);
    }

    private static void AssertDeclaresNothing(Paragraph paragraph)
    {
        Assert.IsNull(paragraph.Properties.Level);
        Assert.IsNull(paragraph.Properties.Alignment);
        Assert.IsNull(paragraph.Properties.MarginLeft);
        Assert.IsNull(paragraph.Properties.Bullet);
        Assert.IsNull(paragraph.Properties.TabStops);
        Assert.IsNull(paragraph.Properties.DefaultRunProperties.Italic);
        Assert.IsNull(paragraph.EndProperties.Bold);
        Assert.IsFalse(paragraph.Properties.HasPreserved);
        Assert.IsFalse(paragraph.EndProperties.HasPreserved);
    }

    // ---- Owned property sets ----

    [TestMethod]
    public void NewParagraph_OwnsPropertySets_ThatDeclareNothing()
    {
        var paragraph = new Paragraph();

        Assert.AreNotSame<ModelNode>(paragraph.Properties, paragraph.EndProperties);
        Assert.AreSame(paragraph, paragraph.Properties.Parent);
        Assert.AreSame(paragraph, paragraph.EndProperties.Parent);
        Assert.AreEqual(0, paragraph.Level);
        AssertDeclaresNothing(paragraph);
    }

    [TestMethod]
    public void PropertySets_AreTheSameInstancesOnEveryRead_AndFollowTheParagraphIntoAPresentation()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(1);

        ParagraphProperties properties = p[0].Properties;
        RunProperties endProperties = p[0].EndProperties;

        Assert.AreSame(properties, p[0].Properties);
        Assert.AreSame(endProperties, p[0].EndProperties);
        Assert.AreSame(presentation, p[0].Properties.Presentation);
        Assert.AreSame(presentation, p[0].EndProperties.Presentation);
        Assert.AreSame(presentation, p[0].Properties.DefaultRunProperties.Presentation);
        Assert.AreSame(presentation, body.Properties.Presentation);
    }

    [TestMethod]
    public void NewBody_OwnsBodyProperties_ThatDeclareNothing()
    {
        var body = new TextBody();

        TextBodyProperties first = body.Properties;

        Assert.AreSame(body, first.Parent);
        Assert.AreSame(first, body.Properties);
        Assert.IsNull(body.Properties.Wrap);
        Assert.IsNull(body.Properties.Anchor);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void BodyAndParagraphs_KeepTheirPropertySets_WhenParagraphsAreAddedAndRemoved()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(2);
        TextBodyProperties bodyProperties = body.Properties;
        ParagraphProperties first = p[0].Properties;

        body.AddParagraph();
        body.RemoveParagraphAt(1);
        body.MoveParagraph(0, 1);

        Assert.AreSame(bodyProperties, body.Properties);
        Assert.AreSame(first, p[0].Properties);
    }

    // ---- Level ----

    [TestMethod]
    public void Level_IsZeroUntilDeclared_AndReadsTheDeclaredLevel()
    {
        var paragraph = new Paragraph();
        Assert.AreEqual(0, paragraph.Level);

        paragraph.Properties.Level = 4;

        Assert.AreEqual(4, paragraph.Level);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(8)]
    public void Level_Set_DeclaresTheLevelOnProperties(int level)
    {
        var paragraph = new Paragraph();

        paragraph.Level = level;

        Assert.AreEqual(level, paragraph.Level);
        Assert.AreEqual(level, paragraph.Properties.Level);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(9)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void Level_OutOfRange_ThrowsAndChangesNothing(int level)
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(1);
        p[0].Level = 3;
        body.MarkLayoutClean();
        long version = presentation.Version;

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => p[0].Level = level);

        Assert.AreEqual("value", exception.ParamName);
        Assert.AreEqual(3, p[0].Level);
        Assert.AreEqual(3, p[0].Properties.Level);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void Level_Set_IncrementsVersionOnceAndMarksBodyDirty()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(1);
        long version = presentation.Version;

        p[0].Level = 5;

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
    }

    [TestMethod]
    public void Level_SetToTheSameValue_ChangesNothing()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(1);
        p[0].Level = 5;
        body.MarkLayoutClean();
        long version = presentation.Version;

        p[0].Level = 5;

        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Changes inside owned property sets ----

    [TestMethod]
    public void ChangeInsideAPropertySet_IncrementsVersionOnce_AndMarksBodyLayoutDirty()
    {
        (string Name, Action<TextBody, Paragraph> Change)[] changes =
        [
            ("Properties.Alignment", static (_, p) => p.Properties.Alignment = TextAlignment.Center),
            ("Properties.MarginLeft", static (_, p) => p.Properties.MarginLeft = Length.FromPoints(10)),
            ("Properties.AddTabStop", static (_, p) => p.Properties.AddTabStop(Tab(100))),
            ("Properties.Bullet", static (_, p) => p.Properties.Bullet = new Bullet.None()),
            ("Properties.DefaultRunProperties.Bold", static (_, p) => p.Properties.DefaultRunProperties.Bold = true),
            ("EndProperties.Italic", static (_, p) => p.EndProperties.Italic = true),
            ("EndProperties.Size", static (_, p) => p.EndProperties.Size = Length.FromPoints(24)),
            ("Level", static (_, p) => p.Level = 1),
            ("Body.Properties.Wrap", static (b, _) => b.Properties.Wrap = TextWrapping.None),
            ("Body.Properties.Anchor", static (b, _) => b.Properties.Anchor = TextAnchor.Center),
            ("Body.Properties.InsetLeft", static (b, _) => b.Properties.InsetLeft = Length.FromPoints(3)),
        ];

        foreach ((string name, Action<TextBody, Paragraph> change) in changes)
        {
            (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(2);
            long version = presentation.Version;
            Assert.IsFalse(body.IsLayoutDirty, name);

            change(body, p[1]);

            Assert.AreEqual(version + 1, presentation.Version, name);
            Assert.IsTrue(body.IsLayoutDirty, name);
        }
    }

    [TestMethod]
    public void ChangeInsideAPropertySet_MarksBodyDirty_BeforeObserversRun()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(1);
        bool? seen = null;
        presentation.VersionStamp.Changed += _ => seen = body.IsLayoutDirty;

        p[0].EndProperties.Bold = true;

        Assert.IsTrue(seen);
    }

    [TestMethod]
    public void ChangeInsideAPropertySet_ToTheValueItHolds_ChangesNothing()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(1);
        p[0].Properties.Alignment = TextAlignment.Right;
        body.MarkLayoutClean();
        long version = presentation.Version;

        p[0].Properties.Alignment = TextAlignment.Right;
        p[0].Properties.MarginLeft = null;
        p[0].EndProperties.Bold = null;
        body.Properties.Wrap = null;

        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void ChangeInsideAPropertySet_OfADetachedBody_MarksItDirtyWithoutAVersion()
    {
        var body = new TextBody();

        body.Properties.Wrap = TextWrapping.None;
        Assert.IsTrue(body.IsLayoutDirty);
        body.MarkLayoutClean();
        body.Paragraphs[0].Properties.Alignment = TextAlignment.Center;
        Assert.IsTrue(body.IsLayoutDirty);
        body.MarkLayoutClean();
        body.Paragraphs[0].EndProperties.Bold = true;

        Assert.IsNull(body.Presentation);
        Assert.IsTrue(body.IsLayoutDirty);
    }

    [TestMethod]
    public void ChangeInsideAPropertySet_OfADetachedParagraph_DoesNotMarkAnyBody()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(2);
        body.RemoveParagraphAt(1);
        body.MarkLayoutClean();
        long version = presentation.Version;

        p[1].Properties.Alignment = TextAlignment.Center;
        p[1].EndProperties.Bold = true;
        p[1].Level = 3;

        Assert.IsFalse(body.IsLayoutDirty);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ChangeInsideAPropertySet_OutsideAnyTextBody_MarksNoBody()
    {
        (Presentation presentation, TextBody body, _) = NewBodyWith(1);
        var standalone = new ParagraphProperties();
        long version = presentation.Version;

        standalone.Alignment = TextAlignment.Center;
        standalone.DefaultRunProperties.Bold = true;

        Assert.IsFalse(body.IsLayoutDirty);
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Last paragraph ----

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_KeepsItsFormattingAsCopies()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(1);
        Paragraph removed = p[0];
        Format(removed, TextAlignment.Center, bold: true);
        long version = presentation.Version;

        body.RemoveParagraphAt(0);

        Paragraph replacement = body.Paragraphs[0];
        Assert.AreEqual(1, body.Paragraphs.Count);
        Assert.AreNotSame(removed, replacement);
        Assert.AreEqual(version + 1, presentation.Version);
        AssertFormatMatches(removed, replacement);
        Assert.AreNotSame(removed.Properties, replacement.Properties);
        Assert.AreNotSame(removed.EndProperties, replacement.EndProperties);
        Assert.AreNotSame(removed.Properties.DefaultRunProperties, replacement.Properties.DefaultRunProperties);
        Assert.AreSame(replacement, replacement.Properties.Parent);
        Assert.AreSame(replacement, replacement.EndProperties.Parent);
        Assert.AreSame(replacement.Properties, replacement.Properties.DefaultRunProperties.Parent);
        Assert.AreSame(removed, removed.Properties.Parent);
        Assert.AreSame(removed, removed.EndProperties.Parent);
        Assert.AreEqual(2, replacement.Level);
        Assert.AreEqual(2, replacement.Properties.Level);
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_CopiesPreservedContentOfPropertySetsButNotOfTheParagraph()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(1);
        Format(p[0], TextAlignment.Left, bold: false);
        p[0].Preserved.Add(Payload("paragraphExt"));

        body.RemoveParagraphAt(0);

        Paragraph replacement = body.Paragraphs[0];
        Assert.IsFalse(replacement.HasPreserved);
        Assert.AreEqual(1, replacement.Properties.Preserved.Count);
        Assert.AreEqual("extLst", replacement.Properties.Preserved[0].LocalName);
        Assert.AreEqual(1, replacement.EndProperties.Preserved.Count);
        Assert.AreEqual("endExt", replacement.EndProperties.Preserved[0].LocalName);
        Assert.AreNotSame(p[0].Properties.Preserved, replacement.Properties.Preserved);
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_ReplacementIsIndependentOfTheRemovedParagraph()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(1);
        Format(p[0], TextAlignment.Center, bold: true);
        body.RemoveParagraphAt(0);
        Paragraph replacement = body.Paragraphs[0];

        replacement.Properties.Alignment = TextAlignment.Right;
        replacement.Properties.AddTabStop(Tab(300));
        replacement.Properties.DefaultRunProperties.Italic = false;
        replacement.EndProperties.Bold = false;
        p[0].Properties.MarginLeft = Length.FromPoints(99);
        p[0].EndProperties.Italic = true;

        Assert.AreEqual(TextAlignment.Center, p[0].Properties.Alignment);
        Assert.HasCount(2, p[0].Properties.TabStops!);
        Assert.AreEqual(true, p[0].Properties.DefaultRunProperties.Italic);
        Assert.AreEqual(true, p[0].EndProperties.Bold);
        Assert.AreEqual(Length.FromPoints(18), replacement.Properties.MarginLeft);
        Assert.IsNull(replacement.EndProperties.Italic);
        Assert.HasCount(3, replacement.Properties.TabStops!);
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_WithNoFormatting_LeavesAParagraphThatDeclaresNothing()
    {
        (_, TextBody body, _) = NewBodyWith(1);

        body.RemoveParagraphAt(0);

        AssertDeclaresNothing(body.Paragraphs[0]);
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_KeepsTheBodyProperties()
    {
        (_, TextBody body, _) = NewBodyWith(1);
        body.Properties.Wrap = TextWrapping.None;
        TextBodyProperties properties = body.Properties;

        body.RemoveParagraphAt(0);

        Assert.AreSame(properties, body.Properties);
        Assert.AreEqual(TextWrapping.None, body.Properties.Wrap);
    }

    [TestMethod]
    public void RemoveParagraphAt_NotTheLastParagraph_LeavesTheOthersFormattingAlone()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(3);
        Format(p[0], TextAlignment.Left, bold: false);
        Format(p[1], TextAlignment.Center, bold: true);
        Format(p[2], TextAlignment.Right, bold: false);
        ParagraphProperties kept = p[2].Properties;

        body.RemoveParagraphAt(1);

        Assert.AreSame(kept, body.Paragraphs[1].Properties);
        Assert.AreEqual(TextAlignment.Right, body.Paragraphs[1].Properties.Alignment);
        Assert.AreEqual(TextAlignment.Center, p[1].Properties.Alignment);
        Assert.AreSame(p[1], p[1].Properties.Parent);
    }

    // ---- InsertParagraph and format source ----

    [TestMethod]
    public void InsertParagraph_Neighbor_CopiesTheFormattingOfThePreviousParagraph()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(3);
        Format(p[0], TextAlignment.Left, bold: false);
        Format(p[1], TextAlignment.Center, bold: true);
        Format(p[2], TextAlignment.Right, bold: false);
        long version = presentation.Version;

        Paragraph inserted = body.InsertParagraph(2, formatFrom: FormatSource.Neighbor);

        Assert.AreSame(inserted, body.Paragraphs[2]);
        AssertFormatMatches(p[1], inserted);
        Assert.AreNotSame(p[1].Properties, inserted.Properties);
        Assert.AreNotSame(p[1].EndProperties, inserted.EndProperties);
        Assert.AreNotSame(p[1].Properties.DefaultRunProperties, inserted.Properties.DefaultRunProperties);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
    }

    [TestMethod]
    public void InsertParagraph_Neighbor_AtTheStart_CopiesTheFormattingOfTheNextParagraph()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(2);
        Format(p[0], TextAlignment.Center, bold: true);
        Format(p[1], TextAlignment.Right, bold: false);

        Paragraph inserted = body.InsertParagraph(0, formatFrom: FormatSource.Neighbor);

        AssertFormatMatches(p[0], inserted);
    }

    [TestMethod]
    public void InsertParagraph_Neighbor_AtTheEnd_CopiesTheFormattingOfTheLastParagraph()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(2);
        Format(p[0], TextAlignment.Center, bold: true);
        Format(p[1], TextAlignment.Right, bold: false);

        Paragraph inserted = body.InsertParagraph(2, formatFrom: FormatSource.Neighbor);

        AssertFormatMatches(p[1], inserted);
    }

    [TestMethod]
    public void InsertParagraph_WithoutFormatSource_AndAddParagraph_CopyTheNeighbour()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(2);
        Format(p[1], TextAlignment.Center, bold: true);

        Paragraph inserted = body.InsertParagraph(2);
        Paragraph added = body.AddParagraph();

        AssertFormatMatches(p[1], inserted);
        AssertFormatMatches(p[1], added);
    }

    [TestMethod]
    public void InsertParagraph_None_DeclaresNothing_EvenNextToAFormattedParagraph()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(2);
        Format(p[0], TextAlignment.Center, bold: true);
        Format(p[1], TextAlignment.Right, bold: false);

        Paragraph first = body.InsertParagraph(0, formatFrom: FormatSource.None);
        Paragraph middle = body.InsertParagraph(2, formatFrom: FormatSource.None);
        Paragraph last = body.InsertParagraph(4, formatFrom: FormatSource.None);

        AssertDeclaresNothing(first);
        AssertDeclaresNothing(middle);
        AssertDeclaresNothing(last);
        Assert.AreEqual(0, middle.Level);
    }

    [TestMethod]
    public void InsertParagraph_Neighbor_ClonesAreIndependentOfTheSourceInBothDirections()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(1);
        Format(p[0], TextAlignment.Center, bold: true);
        Paragraph inserted = body.InsertParagraph(1, formatFrom: FormatSource.Neighbor);

        inserted.Properties.Alignment = TextAlignment.Justify;
        inserted.Properties.RemoveTabStop(new Length(100));
        inserted.EndProperties.Bold = null;
        p[0].Properties.SpaceAfter = TextSpacing.FromPoints(Length.FromPoints(4));
        p[0].Properties.DefaultRunProperties.Bold = true;

        Assert.AreEqual(TextAlignment.Center, p[0].Properties.Alignment);
        Assert.HasCount(2, p[0].Properties.TabStops!);
        Assert.AreEqual(true, p[0].EndProperties.Bold);
        Assert.IsNull(inserted.Properties.SpaceAfter);
        Assert.IsNull(inserted.Properties.DefaultRunProperties.Bold);
        Assert.HasCount(1, inserted.Properties.TabStops!);
    }

    [TestMethod]
    public void InsertParagraph_Neighbor_CopiesAnUnknownTokenWithItsRawToken()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(1);
        p[0].Properties.SetAlignmentToken("futureAlignment");

        Paragraph inserted = body.InsertParagraph(1, formatFrom: FormatSource.Neighbor);

        Assert.AreEqual(TextAlignment.Unknown, inserted.Properties.Alignment);
        Assert.AreEqual("futureAlignment", inserted.Properties.AlignmentRawToken);
    }

    [TestMethod]
    public void InsertParagraph_Neighbor_KeepsTheDeclaredEmptyTabListAndNullTabList()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(1);
        p[0].Properties.SetTabStops([]);

        Paragraph withEmptyList = body.InsertParagraph(1, formatFrom: FormatSource.Neighbor);
        Paragraph none = body.InsertParagraph(1, formatFrom: FormatSource.None);
        Paragraph fromNone = body.InsertParagraph(2, formatFrom: FormatSource.Neighbor);

        Assert.IsNotNull(withEmptyList.Properties.TabStops);
        Assert.IsEmpty(withEmptyList.Properties.TabStops);
        Assert.IsNull(none.Properties.TabStops);
        Assert.IsNull(fromNone.Properties.TabStops);
    }

    [TestMethod]
    public void InsertParagraph_Neighbor_DoesNotCopyPreservedContentOfTheParagraph_ButCopiesThatOfItsPropertySets()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(1);
        Format(p[0], TextAlignment.Center, bold: true);
        p[0].Preserved.Add(Payload("paragraphExt"));

        Paragraph inserted = body.InsertParagraph(1, formatFrom: FormatSource.Neighbor);

        Assert.IsFalse(inserted.HasPreserved);
        Assert.IsTrue(inserted.Properties.HasPreserved);
        Assert.IsTrue(inserted.EndProperties.HasPreserved);
    }

    [TestMethod]
    public void InsertParagraph_Detached_KeepsItsOwnFormatting()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(1);
        Format(p[0], TextAlignment.Center, bold: true);
        var paragraph = new Paragraph();
        ParagraphProperties own = paragraph.Properties;

        body.AddParagraph(paragraph);

        Assert.AreSame(own, paragraph.Properties);
        AssertDeclaresNothing(paragraph);
    }

    // ---- CopyFormatting ----

    [TestMethod]
    public void CopyFormatting_ToADetachedParagraph_ReplacesItsPropertySetsWithClones()
    {
        var source = new Paragraph();
        Format(source, TextAlignment.Center, bold: true);
        var target = new Paragraph();
        ParagraphProperties oldProperties = target.Properties;
        RunProperties oldEndProperties = target.EndProperties;

        Paragraph.CopyFormatting(source, target);

        AssertFormatMatches(source, target);
        Assert.AreNotSame(source.Properties, target.Properties);
        Assert.AreNotSame(source.EndProperties, target.EndProperties);
        Assert.AreSame(target, target.Properties.Parent);
        Assert.AreSame(target, target.EndProperties.Parent);
        Assert.IsNull(oldProperties.Parent);
        Assert.IsNull(oldEndProperties.Parent);
        Assert.AreSame(source, source.Properties.Parent);
    }

    [TestMethod]
    public void CopyFormatting_ToAnAttachedParagraph_Throws()
    {
        (Presentation presentation, _, Paragraph[] p) = NewBodyWith(1);
        var source = new Paragraph();
        source.Properties.Alignment = TextAlignment.Center;
        long version = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => Paragraph.CopyFormatting(source, p[0]));

        Assert.IsNull(p[0].Properties.Alignment);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void CopyFormatting_Null_Throws()
    {
        var paragraph = new Paragraph();

        Assert.AreEqual("source", Assert.ThrowsExactly<ArgumentNullException>(() => Paragraph.CopyFormatting(null!, paragraph)).ParamName);
        Assert.AreEqual("target", Assert.ThrowsExactly<ArgumentNullException>(() => Paragraph.CopyFormatting(paragraph, null!)).ParamName);
    }

    // ---- Test host ----

    /// <summary>A node that holds one text body, standing in for the shapes and table cells of T11.01.08.</summary>
    private sealed class TextHost : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    /// <summary>The hosts of a presentation, so that the bodies they hold are versioned.</summary>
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
}
