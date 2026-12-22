// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>Bulk formatting of bodies, shapes, groups and slides (T11.11.02, spec 11 FR-TXT-242).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-242")]
public sealed class BulkFormatTests
{
    [TestMethod]
    public void ASlide_ReachesEveryRunAndEndOfParagraphSet_OfNestedGroups()
    {
        using Presentation deck = Deck();
        Slide slide = deck.Slides[0];
        long version = deck.Version;

        slide.ApplyRunFormat(new RunFormatPatch { Bold = true });

        Assert.AreEqual(version + 1, deck.Version);
        AssertAll(deck, static properties => properties.Bold == true, 3);
        using Presentation saved = SaveAndLoad(deck);
        AssertAll(saved, static properties => properties.Bold == true, 3);
    }

    [TestMethod]
    public void AGroup_ReachesOnlyItsShapes()
    {
        using Presentation deck = Deck();
        var group = (GroupShape)deck.Slides[0].Shapes.Shapes[1];

        group.ApplyRunFormat(new RunFormatPatch { Italic = true });
        group.ApplyParagraphFormat(new ParagraphFormatPatch { Alignment = TextAlignment.Right, SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(3)) });

        TextBody outside = ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!;
        Assert.IsNull(outside.Paragraphs[0].Properties.Alignment);
        Assert.IsNull(((Run)outside.Paragraphs[0].Items[0]).Properties.Italic);
        TextBody inner = ((AutoShape)((GroupShape)group.Shapes[1]).Shapes[0]).TextBody!;
        Assert.AreEqual(TextAlignment.Right, inner.Paragraphs[0].Properties.Alignment);
        Assert.IsTrue(((Run)inner.Paragraphs[0].Items[0]).Properties.Italic);
    }

    [TestMethod]
    public void ABody_ClearsAndAnInvalidValueChangesNothing()
    {
        using Presentation deck = LoadDeck(P("<a:pPr algn=\"ctr\"/>", R("a", "b=\"1\""), "<a:br/>", R("b", "b=\"1\""), "<a:endParaRPr b=\"1\"/>"));
        TextBody body = BodyOf(deck);

        _ = Assert.ThrowsExactly<ArgumentException>(() => body.ApplyRunFormat(new RunFormatPatch { Italic = true, Language = "en_US" }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.ApplyParagraphFormat(new ParagraphFormatPatch { MarginLeft = Length.Zero, Level = 9 }));
        Assert.IsNull(body.Paragraphs[0].Properties.MarginLeft);

        body.ApplyRunFormat(new RunFormatPatch { Clear = ImmutableHashSet.Create(RunProperty.Bold) });
        body.ApplyParagraphFormat(new ParagraphFormatPatch { Level = 2, Clear = ImmutableHashSet.Create(ParagraphProperty.Alignment) });

        Paragraph paragraph = body.Paragraphs[0];
        Assert.IsNull(paragraph.Properties.Alignment);
        Assert.AreEqual(2, paragraph.Level);
        Assert.IsTrue(paragraph.Items.Select(RunSplitter.PropertiesOf).Append(paragraph.EndProperties).All(static p => p!.Bold is null));
    }

    private static Presentation Deck()
    {
        static string Shape(int id, string text)
        {
            return
            "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"S" + id + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>"
            + "<a:p><a:r><a:t>" + text + "</a:t></a:r><a:br/></a:p><a:p/></p:txBody></p:sp>";
        }

        static string Group(int id, string content)
        {
            return
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + id + "\" name=\"G" + id + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + content + "</p:grpSp>";
        }

        return Formats.Pptx.PageRoundTrip.Load(Formats.Pptx.AreaDecks.BuildSlide(Shape(2, "a") + Group(3, Shape(4, "b") + Group(5, Shape(6, "c")))));
    }

    private static void AssertAll(Presentation deck, Func<RunProperties, bool> holds, int bodies)
    {
        var all = TextScopeWalker.Bodies(deck.Slides[0].Shapes.Shapes).ToList();
        Assert.HasCount(bodies, all);
        foreach (Paragraph paragraph in all.SelectMany(static body => body.Paragraphs))
        {
            Assert.IsTrue(holds(paragraph.EndProperties));
            Assert.IsTrue(paragraph.Items.All(item => holds(RunSplitter.PropertiesOf(item)!)));
        }
    }
}
