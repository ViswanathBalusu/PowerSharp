// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
public sealed class CreateTests
{
    private static readonly Rect2D s_bounds = new(new Length(914_400), new Length(914_400), new Length(6_096_000), new Length(4_064_000));

    [TestMethod]
    public void Defaults_GiveTheLayoutsEmptyNodesAndNoDrawing()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);

        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(s_bounds);
        SmartArtDiagram diagram = frame.Diagram;

        int expected = SmartArtLibrary.BuiltIn.Layouts.Single(static info => info.Layout == SmartArtLayout.BasicBlockList).DefaultNodeCount;
        Assert.HasCount(expected, diagram.Nodes);
        Assert.AreEqual(SmartArtLayout.BasicBlockList, diagram.Layout);
        Assert.AreEqual(SmartArtColorStyle.ColoredFillAccent1, diagram.ColorStyle);
        Assert.AreEqual(SmartArtQuickStyle.SimpleFill, diagram.QuickStyle);
        Assert.AreEqual(SmartArtDrawingState.Absent, diagram.DrawingState);
        Assert.IsTrue(diagram.Nodes.All(static node => node.Point.PropertySet!.PlaceholderText == "[Text]"));
        Assert.IsTrue(diagram.Nodes.All(static node => !node.IsHidden));
        Assert.AreEqual("Diagram " + (frame.Id - 1), frame.Name);
    }

    [TestMethod]
    public void GivenNodes_AreSaved_AndReadBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        _ = slide.Shapes.Shapes.AddSmartArt(
            s_bounds,
            SmartArtLayout.BasicProcess,
            new SmartArtCreateOptions { Nodes = [new("Plan", [new("Scope")]), new("Build")], Reversed = true, ColorStyle = SmartArtColorStyle.DarkFill });

        using Presentation again = SmartArtDeck.Reload(presentation);
        SmartArtDiagram diagram = again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;

        Assert.AreEqual("Plan,Scope,Build", string.Join(',', diagram.GetAllNodes().Select(static node => SmartArtTextScope.TextOf(node))));
        Assert.AreEqual(SmartArtLayout.BasicProcess, diagram.Layout);
        Assert.AreEqual(SmartArtColorStyle.DarkFill, diagram.ColorStyle);
        Assert.IsTrue(diagram.IsReversed);
    }

    [TestMethod]
    public void SavedDataPart_HoldsTheDocumentIdsAndThePointsOfTheTree()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        _ = slide.Shapes.Shapes.AddSmartArt(s_bounds, options: new SmartArtCreateOptions { Nodes = [new("a"), new(null)] });

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        using var zip = new ZipArchive(output, ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.Entries.Single(static part => part.FullName.StartsWith("ppt/diagrams/data", StringComparison.Ordinal));
        using Stream stream = entry.Open();
        var data = XDocument.Load(stream);
        XNamespace dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
        List<XElement> points = [.. data.Descendants(dgm + "pt")];
        XElement document = points.Single(static point => (string?)point.Attribute("type") == "doc").Element(dgm + "prSet")!;

        Assert.AreEqual(SmartArtLibrary.BuiltIn.Layouts.Single(static info => info.Layout == SmartArtLayout.BasicBlockList).UniqueId, (string?)document.Attribute("loTypeId"));
        Assert.IsNotNull(document.Attribute("loCatId"));
        Assert.IsNotNull(document.Attribute("qsTypeId"));
        Assert.IsNotNull(document.Attribute("qsCatId"));
        Assert.IsNotNull(document.Attribute("csTypeId"));
        Assert.IsNotNull(document.Attribute("csCatId"));

        // Two nodes (no type attribute), each with its two transitions; only the empty one prompts.
        Assert.HasCount(2, points.Where(static point => point.Attribute("type") is null).ToList());
        Assert.HasCount(2, points.Where(static point => (string?)point.Attribute("type") == "parTrans").ToList());
        Assert.HasCount(2, points.Where(static point => (string?)point.Attribute("type") == "sibTrans").ToList());
        Assert.HasCount(1, points.Where(point => (string?)point.Element(dgm + "prSet")?.Attribute("phldrT") == "[Text]").ToList());
        Assert.IsFalse(zip.Entries.Any(static part => part.FullName.StartsWith("ppt/diagrams/drawing", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void UnavailableEntry_Throws_AndAddsNothing()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        SmartArtLayout missing = SmartArtLibrary.BuiltIn.Layouts.First(static info => !info.IsAvailable).Layout;
        int shapes = slide.Shapes.Shapes.Count;

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => slide.Shapes.Shapes.AddSmartArt(s_bounds, missing));

        Assert.Contains(missing.ToString(), exception.Message);
        Assert.AreEqual(shapes, slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void BadNodes_Throw_AndAddNothing()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        int shapes = slide.Shapes.Shapes.Count;

        Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.AddSmartArt(
            s_bounds, options: new SmartArtCreateOptions { Nodes = [new("a", Key: new SmartArtNodeKey(1))] }));

        Assert.AreEqual(shapes, slide.Shapes.Shapes.Count);
    }
}
