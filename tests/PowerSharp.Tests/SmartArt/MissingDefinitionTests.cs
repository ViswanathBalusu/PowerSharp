// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

/// <summary>Diagrams whose layout, quick-style or colors part is not in the file (T18.08.04, spec 18 section 8.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-405")]
public sealed class MissingDefinitionTests
{
    private const string Layout = "urn:microsoft.com/office/officeart/2005/8/layout/default";
    private const string QuickStyle = "urn:microsoft.com/office/officeart/2005/8/quickstyle/simple1";
    private const string Colors = "urn:microsoft.com/office/officeart/2005/8/colors/accent1_2";

    [TestMethod]
    [DataRow("layout", "r:dm=\"rId31\" r:qs=\"rId33\" r:cs=\"rId34\"", DisplayName = "no attribute for the layout")]
    [DataRow("quick-style", "r:dm=\"rId31\" r:lo=\"rId32\" r:qs=\"rId99\" r:cs=\"rId34\"", DisplayName = "no relationship for the quick style")]
    [DataRow("colors", "r:dm=\"rId31\" r:lo=\"rId32\" r:qs=\"rId33\" r:cs=\"\"", DisplayName = "empty attribute for the colors")]
    [DataRow("layout quick-style colors", "r:dm=\"rId31\"", DisplayName = "all three")]
    public void MissingPart_IsReplacedByTheLibrary(string missing, string relIds)
    {
        SmartArtDeck deck = Deck(relIds);
        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual("PS1809", deck.SmartArtCodes);
            Diagnostic reported = deck.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS1809");
            Assert.AreEqual(DiagnosticSeverity.Warning, reported.Severity);
            AssertDefinitions(diagram, missing);
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState, "the drawing of the file stays");
        }
    }

    [TestMethod]
    [DataRow("layout", "/ppt/diagrams/layout1.xml")]
    [DataRow("quick-style", "/ppt/diagrams/quickStyle1.xml")]
    [DataRow("colors", "/ppt/diagrams/colors1.xml")]
    public void RelationshipToAPartThatIsNotThere_IsReplacedByTheLibrary(string missing, string part)
    {
        SmartArtDeck deck = Deck(SmartArtDeck.Ids);
        deck.MoreParts = (builder, _) => builder.Parts.Remove(builder.Parts.Single(found => found.PartName == part));
        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual("PS1809", deck.SmartArtCodes);
            AssertDefinitions(diagram, missing);

            // The relationship that led nowhere is gone, and the page names the new part.
            AssertSaved(presentation, missing, changed: part["/ppt/diagrams/".Length..^4]);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("FR-SMA-406")]
    [DataRow("layout", "r:dm=\"rId31\" r:qs=\"rId33\" r:cs=\"rId34\"")]
    [DataRow("layout quick-style colors", "r:dm=\"rId31\"")]
    public void Save_WritesTheDefinitionsOfTheLibrary(string missing, string relIds)
    {
        using Presentation presentation = Deck(relIds).Load();

        AssertSaved(presentation, missing, changed: null);
        AssertSaved(presentation, missing, changed: null);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void ClonedSlideAndFrame_HavePartsOfTheirOwn()
    {
        using Presentation presentation = Deck("r:dm=\"rId31\"").Load();
        Slide slide = presentation.Slides[0];
        _ = slide.Shapes.Shapes.InsertClone(1, SmartArtDeck.FrameOf(presentation));
        _ = presentation.Slides.InsertClone(1, slide);

        var saved = SavedDeck.Save(presentation);
        Assert.AreEqual(string.Empty, saved.Codes);
        (string Slide, string Id)[] named = [.. Enumerable.Range(1, 9).Select(static number => "ppt/slides/slide" + number + ".xml").Where(saved.Has)
            .SelectMany(slide => saved.Xml(slide).Descendants(XName.Get("relIds", SmartArtDeck.Dgm)).Select(ids => (slide, ids.Attribute(XName.Get("lo", Formats.Pptx.Repairs.RepairDeck.R))!.Value)))];
        Assert.HasCount(4, named);
        Assert.HasCount(4, named.Select(use => saved.Relationships(use.Slide)[use.Id].Target).Distinct().ToArray());

        var sink = new CollectingDiagnosticsSink();
        using Presentation again = Formats.Pptx.PageRoundTrip.Load(saved.Package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        SmartArtFrame[] frames = [.. again.Slides.SelectMany(static page => page.Shapes.Shapes).OfType<SmartArtFrame>()];
        Assert.HasCount(4, frames);
        Assert.IsTrue(frames.All(static frame => frame.Diagram.Layout == SmartArtLayout.BasicBlockList));
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString().StartsWith("PS18", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void EditedDiagram_IsWrittenWithTheSubstitute()
    {
        using Presentation presentation = Deck("r:dm=\"rId31\"").Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;
        diagram.SetColorStyle(SmartArtColorStyle.DarkFill);
        _ = diagram.AddNode("New");

        using Presentation again = SmartArtDeck.Reload(presentation);
        SmartArtDiagram read = SmartArtDeck.FrameOf(again).Diagram;

        Assert.HasCount(2, read.Nodes);
        Assert.AreEqual((SmartArtLayout.BasicBlockList, SmartArtColorStyle.DarkFill, SmartArtQuickStyle.SimpleFill), (read.Layout, read.ColorStyle, read.QuickStyle));
    }

    [TestMethod]
    [DataRow("loTypeId=\"urn:test:unknown\" qsTypeId=\"" + QuickStyle + "\" csTypeId=\"" + Colors + "\"", "r:dm=\"rId31\" r:qs=\"rId33\" r:cs=\"rId34\"", "layout", DisplayName = "unknown layout")]
    [DataRow("loTypeId=\"" + Layout + "\" qsTypeId=\"urn:test:unknown\" csTypeId=\"" + Colors + "\"", "r:dm=\"rId31\"", "quick-style", DisplayName = "unknown quick style")]
    [DataRow("loTypeId=\"" + Layout + "\" qsTypeId=\"" + QuickStyle + "\"", "r:dm=\"rId31\"", "colors", DisplayName = "no name for the colors")]
    public void DefinitionThatTheLibraryDoesNotHave_KeepsTheFrameOpaque(string names, string relIds, string kind)
    {
        SmartArtDeck deck = Deck(relIds, names);
        using Presentation presentation = deck.Load();
        var frame = (UnknownGraphicFrame)presentation.Slides[0].Shapes.Shapes[0];

        Assert.AreEqual("PS1801", deck.SmartArtCodes);
        Assert.Contains("the " + kind + " definition is missing", deck.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS1801").Message);
        Assert.Contains("relIds", frame.GraphicData.Text!);
        Assert.IsEmpty(SavedDeck.Save(presentation).Changed(new SavedDeck(deck.Build())), "the parts are kept");
    }

    [TestMethod]
    [Requirement("SR-SMA-002")]
    public void RelationshipToAnotherKindOfPart_IsNotReplaced()
    {
        SmartArtDeck deck = Deck("r:dm=\"rId31\" r:lo=\"rId33\" r:qs=\"rId33\" r:cs=\"rId34\"");
        using Presentation presentation = deck.Load();

        _ = Assert.IsInstanceOfType<UnknownGraphicFrame>(presentation.Slides[0].Shapes.Shapes[0]);
        Assert.AreEqual("PS1801", deck.SmartArtCodes);
    }

    private static SmartArtDeck Deck(string relIds, string? names = null)
    {
        var deck = new SmartArtDeck { RelIds = relIds };
        names ??= "loTypeId=\"" + Layout + "\" qsTypeId=\"" + QuickStyle + "\" csTypeId=\"" + Colors + "\"";
        deck.Data = deck.Data.Replace("<dgm:pt modelId=\"0\" type=\"doc\"/>", "<dgm:pt modelId=\"0\" type=\"doc\"><dgm:prSet " + names + "/></dgm:pt>", StringComparison.Ordinal);
        return deck;
    }

    // The definitions of the deck itself are empty and have no identifier.
    private static void AssertDefinitions(SmartArtDiagram diagram, string missing)
    {
        string[] kinds = missing.Split(' ');
        Assert.AreEqual(kinds.Contains("layout") ? Layout : string.Empty, diagram.Definitions!.Layout!.UniqueId);
        Assert.AreEqual(kinds.Contains("quick-style") ? QuickStyle : string.Empty, diagram.Definitions.QuickStyle!.UniqueId);
        Assert.AreEqual(kinds.Contains("colors") ? Colors : string.Empty, diagram.Definitions.Colors!.UniqueId);
    }

    private static void AssertSaved(Presentation presentation, string missing, string? changed)
    {
        var saved = SavedDeck.Save(presentation);
        Assert.AreEqual(string.Empty, saved.Codes);
        XElement ids = saved.Xml("ppt/slides/slide1.xml").Descendants(XName.Get("relIds", SmartArtDeck.Dgm)).Single();
        System.Collections.Generic.Dictionary<string, (string Type, string Target)> relationships = saved.Relationships("ppt/slides/slide1.xml");
        foreach ((string kind, string attribute, string type) in new[] { ("layout", "lo", "diagramLayout"), ("quick-style", "qs", "diagramQuickStyle"), ("colors", "cs", "diagramColors") })
        {
            (string foundType, string target) = relationships[ids.Attribute(XName.Get(attribute, Formats.Pptx.Repairs.RepairDeck.R))!.Value];
            Assert.AreEqual(type, foundType);
            Assert.IsTrue(saved.Has("ppt/" + target.Replace("../", string.Empty, StringComparison.Ordinal)), kind);
        }

        Assert.IsTrue(relationships.Values.Where(static relationship => relationship.Target.Contains("diagrams", StringComparison.Ordinal))
            .All(relationship => saved.Has("ppt/" + relationship.Target.Replace("../", string.Empty, StringComparison.Ordinal))));
        if (changed is not null)
        {
            Assert.Contains(changed, saved.Diagrams);
        }

        var sink = new CollectingDiagnosticsSink();
        using Presentation again = Formats.Pptx.PageRoundTrip.Load(saved.Package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        AssertDefinitions(SmartArtDeck.FrameOf(again).Diagram, missing);
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString().StartsWith("PS18", StringComparison.Ordinal)));
    }
}
