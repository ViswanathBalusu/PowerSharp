// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The repairs of duplicate model IDs and of references that lead nowhere (T18.08.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-403")]
[Requirement("FR-SMA-404")]
[Requirement("FR-SMA-406")]
public sealed partial class ReferenceRepairTests
{
    // The model is that of EditingDeck.Data("A B"): the nodes A and B below the document point 0, each with its connection Xc and its transition points Xp and Xs.
    private const string Points = "0 A Ap As B Bp Bs";
    private const string ToA = "Ac:0>A@0(Ap,As)";
    private const string ToB = "Bc:0>B@1(Bp,Bs)";

    private const string PointB = "<dgm:pt modelId=\"B\"/>";
    private const string TransitionB = "<dgm:pt modelId=\"Bs\" type=\"sibTrans\" cxnId=\"Bc\"/>";

    [TestMethod]
    [DataRow("", "<dgm:pt modelId=\"A\"/>", "PS1803 PS1802", Points + " * * *", ToA + " " + ToB + " *:0>*@2(*,*)", DisplayName = "two points with one ID")]
    [DataRow(
        "", "<dgm:pt modelId=\"AC\" type=\"pres\"/>", "PS1803", Points + " AC", "*:0>A@0(Ap,As) " + ToB, DisplayName = "connection with the ID of a point")]
    [DataRow("modelId=\"Bc\" srcId", "modelId=\"Ac\" srcId", "PS1803 PS1804", Points, ToA + " *:0>B@1(Bp,Bs)", DisplayName = "two connections with one ID")]
    [DataRow("", "<dgm:cxn modelId=\"x\" srcId=\"0\" destId=\"Z\" srcOrd=\"2\" destOrd=\"0\"/>", "PS1804", Points, ToA + " " + ToB, DisplayName = "connection to no point")]
    [DataRow("", "<dgm:cxn modelId=\"x\" type=\"presOf\" srcId=\"A\" destId=\"Z\" srcOrd=\"0\" destOrd=\"0\"/>", "PS1804", Points, ToA + " " + ToB, DisplayName = "presentation connection to no point")]
    [DataRow(TransitionB, "", "PS1804", "0 A Ap As B Bp Bs", ToA + " " + ToB, DisplayName = "missing transition point keeps the named ID")]
    [DataRow(" sibTransId=\"Bs\"", "", "PS1804", Points, ToA + " " + ToB, DisplayName = "transition point found by its connection")]
    [DataRow("parTransId=\"Bp\"", "parTransId=\"Ap\"", "PS1804", Points, ToA + " " + ToB, DisplayName = "transition point of another connection")]
    [DataRow("", "<dgm:pt modelId=\"o\" type=\"sibTrans\" cxnId=\"gone\"/>", "PS1804", Points, ToA + " " + ToB, DisplayName = "orphan transition point")]
    [DataRow(
        "", "<dgm:pt modelId=\"o\" type=\"parTrans\"/><dgm:pt modelId=\"v\" type=\"pres\"/><dgm:cxn modelId=\"x\" type=\"presOf\" srcId=\"o\" destId=\"v\" srcOrd=\"0\" destOrd=\"0\"/>",
        "PS1804", Points + " v", ToA + " " + ToB, DisplayName = "connection to an orphan transition point")]
    [DataRow("srcOrd=\"1\"", "srcOrd=\"7\"", "PS1804", Points, ToA + " " + ToB, DisplayName = "gap in the sibling order")]
    [DataRow("srcOrd=\"1\"", "srcOrd=\"0\"", "PS1804", Points, ToA + " " + ToB, DisplayName = "one sibling order twice")]
    public void Load_RepairsIdsAndReferences(string remove, string add, string codes, string points, string connections)
    {
        var deck = new SmartArtDeck { Data = Data(remove, add) };
        using Presentation presentation = deck.Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;

        Assert.AreEqual(codes, deck.SmartArtCodes);
        Assert.AreEqual(points, Guids().Replace(string.Join(' ', diagram.Data.Points.Select(static point => point.ModelId)), "*"));
        Assert.AreEqual(connections, Describe(diagram));
        Assert.IsEmpty(SmartArtInvariants.Check(diagram).Where(static violation =>
            violation.Invariant is SmartArtInvariant.DocumentPoint or SmartArtInvariant.NodeTree or SmartArtInvariant.SiblingOrder
                or SmartArtInvariant.Transitions or SmartArtInvariant.UniqueIds));

        // The repaired model needs no repair again, and the same file is repaired the same way.
        SmartArtDiagram reloaded = EditingDeck.Reload(diagram, out Presentation other);
        using (other)
        {
            Assert.AreEqual(EditingDeck.Xml(diagram), EditingDeck.Xml(reloaded));
        }

        using Presentation again = new SmartArtDeck { Data = Data(remove, add) }.Load();
        Assert.AreEqual(EditingDeck.Xml(diagram), EditingDeck.Xml(SmartArtDeck.FrameOf(again).Diagram));
        Assert.ThrowsExactly<CorruptDocumentException>(() => new SmartArtDeck { Data = Data(remove, add) }.Load(new LoadOptions { Repair = RepairPolicy.Strict }));
    }

    [TestMethod]
    public void ManyDuplicates_AreRepairedInOnePass()
    {
        // Close to the limit of 20,000 points and connections.
        var points = new StringBuilder("<dgm:pt modelId=\"0\" type=\"doc\"/>");
        for (int i = 0; i < 4_000; i++)
        {
            _ = points.Append("<dgm:pt modelId=\"A\"/>");
        }

        var deck = new SmartArtDeck { Data = "<dgm:ptLst>" + points + "</dgm:ptLst>" };
        using Presentation presentation = deck.Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;

        Assert.AreEqual("PS1803 PS1802", deck.SmartArtCodes);
        Assert.HasCount(4_000, diagram.Nodes);
        Assert.HasCount(1 + (3 * 4_000), diagram.Data.Points.Select(static point => point.ModelId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    // The items of add go to the list of their kind; with a removed text, add takes its place.
    private static string Data(string remove, string add)
    {
        string data = EditingDeck.Data("A B");
        if (remove.Length > 0)
        {
            Assert.Contains(remove, data);
            return data.Replace(remove, add, StringComparison.Ordinal);
        }

        int split = add.IndexOf("<dgm:cxn", StringComparison.Ordinal);
        (string morePoints, string moreConnections) = split < 0 ? (add, string.Empty) : (add[..split], add[split..]);
        return EditingDeck.Data("A B", morePoints, moreConnections);
    }

    private static string Describe(SmartArtDiagram diagram)
    {
        return Guids().Replace(
            string.Join(' ', diagram.Data.Connections.Select(static connection =>
                $"{connection.ModelId}:{connection.SourceId}>{connection.DestinationId}@{connection.SourceOrder}({connection.ParentTransitionId},{connection.SiblingTransitionId})")),
            "*");
    }

    [GeneratedRegex(@"\{[0-9A-F-]{36}\}")]
    private static partial Regex Guids();
}
