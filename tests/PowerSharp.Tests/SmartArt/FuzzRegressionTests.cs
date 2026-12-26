// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.Tests.SmartArt;

/// <summary>What the fuzz targets of the diagram parts found (T18.27.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FuzzRegressionTests
{
    // The writer planned what a shape keeps, but not what its style keeps, so that every save of such a drawing failed.
    [TestMethod]
    [Requirement("SR-SMA-101")]
    public void StyleOfADrawingShape_KeepsAnUnknownElement()
    {
        const string Style = "<dsp:style><x:more x:a=\"1\"/><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:fillRef>"
            + "<a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"/></dsp:style>";
        string shape = "<dsp:sp modelId=\"5\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/>" + Style + "</dsp:sp>";
        SmartArtDiagram diagram = new SmartArtDeck { Shapes = shape }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            SmartArtDrawing drawing = diagram.Drawing!;

            Assert.HasCount(1, DrawingPartWriter.GetShapeHashes(drawing, ResourceLimits.Server));

            // The edit makes the save write the part again.
            drawing.Shapes[0].Style!.Line = new StyleMatrixReference(1, ColorSpec.FromSrgb(1, 2, 3));
            using var output = new MemoryStream();
            presentation.Save(output, DocumentFormat.Pptx);
            using var zip = new ZipArchive(output, ZipArchiveMode.Read);
            using Stream part = zip.Entries.Single(static entry => entry.FullName.StartsWith("ppt/diagrams/drawing", StringComparison.Ordinal)).Open();
            XElement style = XDocument.Load(part).Descendants(XName.Get("style", SmartArtDeck.Dsp)).Single();
            Assert.AreEqual("more lnRef fillRef effectRef fontRef", string.Join(' ', style.Elements().Select(static element => element.Name.LocalName)));
        }
    }

    // The repair left the connection, so that a point that is no node had a place among the siblings.
    [TestMethod]
    [DataRow("")]
    [DataRow("pres")]
    [Requirement("FR-SMA-402")]
    public void ParentConnectionToAPointThatIsNoNode_IsRemoved(string type)
    {
        var deck = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"/>" + SmartArtDeck.Transitions + "<dgm:pt modelId=\"9\" type=\"" + type + "\"/></dgm:ptLst><dgm:cxnLst>"
                + "<dgm:cxn modelId=\"8\" srcId=\"0\" destId=\"9\" srcOrd=\"0\" destOrd=\"0\"/>" + SmartArtDeck.Connection.Replace("srcOrd=\"0\"", "srcOrd=\"1\"", StringComparison.Ordinal) + "</dgm:cxnLst>",
        };
        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual("PS1802", deck.SmartArtCodes);
            Assert.AreEqual("2", string.Join(' ', diagram.Data.Connections.Select(static connection => connection.ModelId)));
            Assert.AreEqual(0u, diagram.Data.Connections[0].SourceOrder);
            Assert.IsEmpty(SmartArtInvariants.Check(diagram).Where(static violation => violation.Invariant != SmartArtInvariant.PresentationTree));
        }
    }

    // The repair takes the connection away, and the save wrote presentation points that belong to no tree.
    [TestMethod]
    [Requirement("FR-SMA-404")]
    public void PresentationTreeThatARepairBroke_IsBuiltAgainByTheSave()
    {
        using var package = new MemoryStream();
        using (var presentation = Presentation.Create())
        {
            SmartArtFrame frame = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddSmartArt(
                new Rect2D(Length.Zero, Length.Zero, Length.FromCentimeters(20), Length.FromCentimeters(12)), options: new SmartArtCreateOptions { Nodes = [new("a"), new("b")] });
            frame.Diagram.Nodes[1].Format.Primary.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
            presentation.Save(package, DocumentFormat.Pptx);
        }

        using (var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.Entries.Single(static part => part.FullName.StartsWith("ppt/diagrams/data", StringComparison.Ordinal));
            using Stream stream = entry.Open();
            var data = XDocument.Load(stream);
            data.Descendants(XName.Get("cxn", SmartArtDeck.Dgm)).First(static connection => (string?)connection.Attribute("type") == "presParOf").SetAttributeValue("srcId", "{00000000-0000-0000-0000-00000000DEAD}");
            stream.SetLength(0);
            data.Save(stream);
        }

        package.Position = 0;
        using var saved = new MemoryStream();
        using (var damaged = Presentation.Load(package))
        {
            Assert.AreEqual(SmartArtInvariant.PresentationTree, Violations(damaged).Select(static violation => violation.Invariant).Distinct().Single());
            damaged.Save(saved, DocumentFormat.Pptx);
        }

        saved.Position = 0;
        using var reloaded = Presentation.Load(saved);
        Assert.IsEmpty(Violations(reloaded));
        Assert.IsInstanceOfType<SolidFill>(DiagramOf(reloaded).Nodes[1].Format.Primary.Fill);
    }

    private static SmartArtDiagram DiagramOf(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;
    }

    private static IReadOnlyList<SmartArtViolation> Violations(Presentation presentation)
    {
        return SmartArtInvariants.Check(DiagramOf(presentation));
    }
}
