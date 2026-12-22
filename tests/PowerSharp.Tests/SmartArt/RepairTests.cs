// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The repairs of the document point and of the node tree (T18.08.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-400")]
[Requirement("FR-SMA-401")]
[Requirement("FR-SMA-402")]
[Requirement("FR-SMA-406")]
public sealed class RepairTests
{
    private const string Doc = "<dgm:pt modelId=\"d\" type=\"doc\"/>";

    [TestMethod]
    [DataRow("<dgm:pt modelId=\"A\"/><dgm:pt modelId=\"B\"/>", "", "A B", "0", DisplayName = "no document point")]
    [DataRow("<dgm:pt modelId=\"A\"/><dgm:pt modelId=\"B\"/>", "d>A d>B", "A B", "0", DisplayName = "connections of a lost document point")]
    [DataRow(Doc + "<dgm:pt modelId=\"A\"/><dgm:pt modelId=\"e\" type=\"doc\"/><dgm:pt modelId=\"B\"/>", "d>A e>B", "A e{B}", "e", DisplayName = "two document points")]
    [DataRow(Doc + "<dgm:pt modelId=\"A\"/><dgm:pt modelId=\"B\"/><dgm:pt modelId=\"C\"/>", "d>C A>B B>A", "C A{B}", "A", DisplayName = "cycle")]
    [DataRow(Doc + "<dgm:pt modelId=\"A\"/>", "A>A", "A", "A", DisplayName = "node below itself")]
    [DataRow(Doc + "<dgm:pt modelId=\"A\"/>", "d>A A>d", "A", "d", DisplayName = "document point with a parent")]
    [DataRow(Doc + "<dgm:pt modelId=\"B\"/><dgm:pt modelId=\"A\"/><dgm:pt modelId=\"C\"/>", "d>A A>C", "A{C} B", "B", DisplayName = "orphan")]
    [DataRow(Doc + "<dgm:pt modelId=\"A\"/><dgm:pt modelId=\"B\"/><dgm:pt modelId=\"C\"/>", "d>A d>B B>C A>C", "A B{C}", "C", DisplayName = "two parents")]
    public void Load_RepairsTheTree(string points, string connections, string outline, string affected)
    {
        var deck = new SmartArtDeck { Data = Data(points, connections) };
        using Presentation presentation = deck.Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;

        Assert.AreEqual(outline, EditingDeck.Outline(diagram));
        Assert.AreEqual("PS1802", deck.SmartArtCodes);
        Assert.Contains(affected, deck.Diagnostics.Single(static each => each.Code.ToString() == "PS1802").Arguments.Single(static each => each.Key == "points").Value.Split(' '));
        Assert.IsEmpty(SmartArtInvariants.Check(diagram).Where(static violation =>
            violation.Invariant is SmartArtInvariant.DocumentPoint or SmartArtInvariant.NodeTree or SmartArtInvariant.UniqueIds));

        // The repaired model is written as a file that needs no repair, and the same file is repaired the same way.
        SmartArtDiagram reloaded = EditingDeck.Reload(diagram, out Presentation other);
        using (other)
        {
            Assert.AreEqual(outline, EditingDeck.Outline(reloaded));
        }

        using Presentation again = new SmartArtDeck { Data = Data(points, connections) }.Load();
        Assert.AreEqual(EditingDeck.Xml(diagram), EditingDeck.Xml(SmartArtDeck.FrameOf(again).Diagram));
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_RefusesADiagramThatNeedsARepair()
    {
        var strict = new LoadOptions { Repair = RepairPolicy.Strict };

        CorruptDocumentException refused = Assert.ThrowsExactly<CorruptDocumentException>(() => new SmartArtDeck { Data = Data("<dgm:pt modelId=\"A\"/>", string.Empty) }.Load(strict));
        using Presentation sound = new SmartArtDeck { Data = EditingDeck.Data("A{B} C") }.Load(strict);

        Assert.AreEqual("PS1802", refused.Code.ToString());
        Assert.IsInstanceOfType<SmartArtFrame>(SmartArtDeck.FrameOf(sound));
    }

    [TestMethod]
    public void NewIds_ComeFromTheSeedOfThePresentation()
    {
        string data = Data(Doc + "<dgm:pt modelId=\"A\"/>", string.Empty);

        Assert.AreEqual(Ids(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)), Ids(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)));
        Assert.AreNotEqual(Ids(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)), Ids(new Guid(11, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)));

        string Ids(Guid seed)
        {
            using Presentation presentation = new SmartArtDeck { Data = data }.Load(new LoadOptions { IdSeed = seed });
            return string.Join(' ', SmartArtDeck.FrameOf(presentation).Diagram.Data.Connections.Select(static connection => connection.ModelId));
        }
    }

    [TestMethod]
    public void SoundModel_IsNotChanged()
    {
        var deck = new SmartArtDeck { Data = EditingDeck.Data("A{B} C") };
        using Presentation presentation = deck.Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;

        Assert.AreEqual(string.Empty, deck.SmartArtCodes);
        Assert.IsEmpty(SmartArtInvariants.Check(diagram).Where(static violation => violation.Invariant != SmartArtInvariant.PresentationTree));
    }

    // Each entry of connections is "source>destination", with its transition points.
    private static string Data(string points, string connections)
    {
        string[] pairs = connections.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
        string transitions = string.Concat(pairs.Select(static (_, i) => $"<dgm:pt modelId=\"p{i}\" type=\"parTrans\" cxnId=\"c{i}\"/><dgm:pt modelId=\"s{i}\" type=\"sibTrans\" cxnId=\"c{i}\"/>"));
        string list = string.Concat(pairs.Select((pair, i) =>
            $"<dgm:cxn modelId=\"c{i}\" srcId=\"{pair.Split('>')[0]}\" destId=\"{pair.Split('>')[1]}\" srcOrd=\"{pairs.Take(i).Count(each => each.Split('>')[0] == pair.Split('>')[0])}\" destOrd=\"0\" parTransId=\"p{i}\" sibTransId=\"s{i}\"/>"));
        return "<dgm:ptLst>" + points + transitions + "</dgm:ptLst><dgm:cxnLst>" + list + "</dgm:cxnLst>";
    }
}
