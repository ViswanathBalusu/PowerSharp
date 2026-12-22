// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-294")]
[Requirement("FR-TXT-295")]
[Requirement("FR-TXT-296")]
[Requirement("FR-TXT-341")]
public sealed class TextScopeWalkerTests
{
    private const string SlideShapes = "@n1 @n1a @n2 @g1 @g2 @c00 @c01 @c10 @c11 @last";

    private const string Everything = SlideShapes + " @notes1 @s2 @notes2 @layout @master @notesMaster @handout";

    private const TextSearchScopes AllScopes = TextSearchScopes.Slides | TextSearchScopes.Notes | TextSearchScopes.Layouts
        | TextSearchScopes.Masters | TextSearchScopes.NotesMaster | TextSearchScopes.HandoutMaster;

    private static readonly Rect2D s_box = new(new Length(0), new Length(0), new Length(1_000_000), new Length(200_000));

    [TestMethod]
    public void Walk_VisitsEveryContainerInDocumentOrder()
    {
        using Presentation presentation = Deck();
        long version = presentation.Version;

        Assert.AreEqual(Everything, Visit(presentation, new TextSearchOptions { Scopes = AllScopes }));
        Assert.AreEqual(version, presentation.Version, "Reading changes nothing.");
        SmartArtNode silent = SmartArtDeck.FrameOf(presentation).Diagram.GetAllNodes()[^1];
        Assert.IsNull(silent.Point.TextBody, "A node without text gets none.");
        AutoShape bare = presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Name == "Bare");
        Assert.IsNull(bare.TextBody);
    }

    [TestMethod]
    [DataRow(TextSearchScopes.Slides, SlideShapes + " @s2")]
    [DataRow(TextSearchScopes.Notes, "@notes1 @notes2")]
    [DataRow(TextSearchScopes.Layouts, "@layout")]
    [DataRow(TextSearchScopes.Masters, "@master")]
    [DataRow(TextSearchScopes.NotesMaster, "@notesMaster")]
    [DataRow(TextSearchScopes.HandoutMaster, "@handout")]
    [DataRow(TextSearchScopes.None, "")]
    public void Walk_EachScopeFlagSelectsItsPages(TextSearchScopes scopes, string expected)
    {
        using Presentation presentation = Deck();

        Assert.AreEqual(expected, Visit(presentation, new TextSearchOptions { Scopes = scopes }));
    }

    [TestMethod]
    public void Walk_FollowsTheIncludeOptions()
    {
        using Presentation presentation = Deck();
        TextSearchOptions both = TextSearchOptions.Default with { Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes };

        Assert.AreEqual("@g1 @g2 @c00 @c01 @c10 @c11 @last @s2", Visit(presentation, TextSearchOptions.Default with { IncludeSmartArt = false }));
        Assert.AreEqual("@n1 @n1a @n2 @g1 @g2 @last @s2", Visit(presentation, TextSearchOptions.Default with { IncludeTables = false }));
        presentation.Slides[0].Hidden = true;
        Assert.AreEqual(SlideShapes + " @notes1 @s2 @notes2", Visit(presentation, both));
        Assert.AreEqual("@s2 @notes2", Visit(presentation, both with { IncludeHiddenSlides = false }));
    }

    [TestMethod]
    public void Walk_WithinRestrictsToTheSubtrees()
    {
        using Presentation presentation = Deck();
        Slide first = presentation.Slides[0];
        GroupShape group = first.Shapes.Shapes.OfType<GroupShape>().Single();
        PowerSharp.Tables.Table table = first.Shapes.Shapes.OfType<PowerSharp.Tables.Table>().Single();
        TextSearchOptions all = TextSearchOptions.Default with { Scopes = AllScopes };

        Assert.AreEqual(
            "@g1 @g2 @c10",
            Visit(presentation, all with { Within = [ElementRef.Of(table[1, 0]), ElementRef.Of(group)] }));
        Assert.AreEqual("@s2 @notes2", Visit(presentation, all with { Within = [ElementRef.Of(presentation.Slides[presentation.Slides.Count - 1])] }));
        Assert.AreEqual("@n1 @n1a @n2", Visit(presentation, all with { Within = [ElementRef.Of(SmartArtDeck.FrameOf(presentation))] }));
        Assert.AreEqual(string.Empty, Visit(presentation, all with { Within = [] }));
        Assert.AreEqual(Everything, Visit(presentation, all with { Within = [ElementRef.Deck] }));
        Assert.ThrowsExactly<ArgumentException>(() => Visit(presentation, all with { Within = [ElementRef.Parse("slide:999999")] }));
    }

    [TestMethod]
    public void SearchableText_StandsOpaqueItemsAsObjectReplacements()
    {
        using Presentation presentation = Deck();
        Paragraph paragraph = presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Name == "Items").TextBody!.Paragraphs[0];
        paragraph.InsertMath(AgentText.GetLength(paragraph), MathItem.FromContent(new MathZone()));
        Assert.IsInstanceOfType<PreservedInline>(paragraph.Items[1]);

        // "ab", preserved, field "12", line break, "c", math.
        var without = SearchableText.Create(paragraph, includeFields: false);
        var with = SearchableText.Create(paragraph, includeFields: true);

        Assert.AreEqual("ab\uFFFC\uFFFC\nc\uFFFC", without.Text);
        Assert.AreEqual("ab\uFFFC12\nc\uFFFC", with.Text);
        Assert.IsNull(without.FindBarrier(0, 2));
        Assert.IsInstanceOfType<PreservedInline>(without.FindBarrier(1, 3));
        Assert.IsInstanceOfType<TextField>(without.FindBarrier(3, 1));
        Assert.IsNull(with.FindBarrier(3, 4));
        Assert.IsInstanceOfType<MathItem>(with.FindBarrier(7, 1));
        Assert.AreEqual(5, without.ToAgentOffset(4), "The field is two units long in agent text.");
        Assert.AreEqual(8, without.ToAgentOffset(7));
        Assert.AreEqual(8, with.ToAgentOffset(8));
    }

    [TestMethod]
    public void Options_RejectBadTimeoutsLimitsAndRefs()
    {
        TextSearchOptions[] invalid =
        [
            new() { RegexTimeout = TimeSpan.Zero },
            new() { RegexTimeout = System.Threading.Timeout.InfiniteTimeSpan },
            new() { RegexTimeout = TimeSpan.FromSeconds(10) + TimeSpan.FromTicks(1) },
            new() { MaxMatches = 0 },
            new() { Scopes = (TextSearchScopes)64 },
            new() { Within = [ElementRef.Parse("slide:256/shape:2/text@0..1")] },
        ];

        foreach (TextSearchOptions options in invalid)
        {
            Assert.ThrowsExactly<ArgumentException>(options.Validate, options.ToString());
        }

        (TextSearchOptions.Default with { RegexTimeout = TimeSpan.FromSeconds(10) }).Validate();
        Assert.AreEqual(100_000, TextSearchOptions.Default.MaxMatches);
        Assert.AreEqual(TimeSpan.FromSeconds(1), TextSearchOptions.Default.RegexTimeout);
    }

    private static string Visit(Presentation presentation, TextSearchOptions options)
    {
        return string.Join(' ', TextScopeWalker.Walk(presentation, options)
            .Select(static entry => AgentText.GetText(entry.Paragraph))
            .Where(static text => text.StartsWith('@')));
    }

    private static string Text(string text)
    {
        return "<a:bodyPr/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p>";
    }

    private static string Box(int id, string name, string body)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"" + name + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>" + body + "</p:sp>";
    }

    private static string TextShape(int id, string text)
    {
        return Box(id, "Shape " + id, "<p:txBody>" + Text(text) + "</p:txBody>");
    }

    private static string Group(int id, string content)
    {
        return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + id + "\" name=\"Group " + id + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + content + "</p:grpSp>";
    }

    private static string Row(string first, string second)
    {
        return "<a:tr h=\"500\"><a:tc><a:txBody>" + Text(first) + "</a:txBody></a:tc><a:tc><a:txBody>" + Text(second) + "</a:txBody></a:tc></a:tr>";
    }

    private static string Node(int id, string text)
    {
        return "<dgm:pt modelId=\"" + id + "\"><dgm:t>" + Text(text) + "</dgm:t></dgm:pt>";
    }

    private static string Connection(int id, int from, int to, int order)
    {
        return "<dgm:cxn modelId=\"" + id + "\" srcId=\"" + from + "\" destId=\"" + to + "\" srcOrd=\"" + order + "\" destOrd=\"0\"/>";
    }

    // The first slide: SmartArt (nodes listed out of order, one without text), nested groups, a table, a shape without text and one with
    // every kind of inline item. A last slide, both notes slides and one shape on a layout, a master and the two other masters.
    private static Presentation Deck()
    {
        string table = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"20\" name=\"Table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000\" cy=\"1000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + "<a:tbl><a:tblGrid><a:gridCol w=\"1000\"/><a:gridCol w=\"1000\"/></a:tblGrid>" + Row("@c00", "@c01") + Row("@c10", "@c11") + "</a:tbl>"
            + "</a:graphicData></a:graphic></p:graphicFrame>";
        const string items = "<p:txBody><a:bodyPr/><a:p><a:r><a:t>ab</a:t></a:r><x:inline xmlns:x=\"urn:test:x\"/>"
            + "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>12</a:t></a:fld><a:br/><a:r><a:t>c</a:t></a:r></a:p></p:txBody>";
        var deck = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/>" + Node(2, "@n2") + Node(1, "@n1") + Node(3, "@n1a") + "<dgm:pt modelId=\"4\"/></dgm:ptLst>"
                + "<dgm:cxnLst>" + Connection(11, 0, 2, 1) + Connection(10, 0, 1, 0) + Connection(12, 1, 3, 0) + Connection(13, 0, 4, 2) + "</dgm:cxnLst>"
                + SmartArtDeck.Link,
            MoreShapes = Group(10, TextShape(11, "@g1") + Group(12, TextShape(13, "@g2"))) + table
                + Box(30, "Bare", string.Empty) + Box(31, "Items", items) + TextShape(32, "@last"),
        };
        Presentation presentation = deck.Load();
        Slide first = presentation.Slides[0];
        Slide second = presentation.Slides.Add(presentation.Layouts[0]);
        _ = second.Shapes.Shapes.AddTextBox(s_box, "@s2");
        _ = first.EnsureNotes().Shapes.Shapes.AddTextBox(s_box, "@notes1");
        _ = second.EnsureNotes().Shapes.Shapes.AddTextBox(s_box, "@notes2");
        _ = presentation.Layouts[0].Shapes.Shapes.AddTextBox(s_box, "@layout");
        _ = presentation.Masters[0].Shapes.Shapes.AddTextBox(s_box, "@master");
        _ = presentation.EnsureNotesMaster().Shapes.Shapes.AddTextBox(s_box, "@notesMaster");
        _ = presentation.EnsureHandoutMaster().Shapes.Shapes.AddTextBox(s_box, "@handout");
        return presentation;
    }
}
