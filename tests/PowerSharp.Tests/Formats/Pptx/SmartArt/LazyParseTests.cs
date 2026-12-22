// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>The parts of a diagram that a load does not parse (NFR-SMA-001).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("NFR-SMA-001")]
[Requirement("NFR-SMA-006")]
public sealed class LazyParseTests
{
    [TestMethod]
    public void UntouchedParts_AreNotParsed()
    {
        SmartArtDiagram diagram = new SmartArtDeck().LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            // An edit of the slide only: an edit of the nodes needs the definition for the presentation points.
            ((SmartArtFrame)diagram.Parent!).Name = "Edited";
            presentation.Save(Stream.Null, DocumentFormat.Pptx);

            Assert.IsFalse(diagram.Definitions!.IsLayoutRead);
            Assert.IsNull(diagram.DrawingIfRead);

            Assert.IsNotNull(diagram.Definitions.Layout);
            Assert.HasCount(1, diagram.Drawing!.Shapes);
            Assert.IsTrue(diagram.Definitions.IsLayoutRead);
            Assert.AreSame(diagram.Drawing, diagram.DrawingIfRead);
        }
    }

    [TestMethod]
    public void DrawingWithRelationships_IsParsedWithThePage()
    {
        var deck = new SmartArtDeck
        {
            Relate = static (_, drawing) => _ = drawing.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../media/image1.png", id: "rId1"),
        };
        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.IsNotNull(diagram.DrawingIfRead);
        }
    }

    [TestMethod]
    public void EmptyShapeProperties_AreReadLikeThoseWithSeparateTags()
    {
        var deck = new SmartArtDeck { Data = "<dgm:ptLst><dgm:pt modelId=\"1\"><dgm:spPr/></dgm:pt><dgm:pt modelId=\"2\"><dgm:spPr></dgm:spPr></dgm:pt></dgm:ptLst>" };
        SmartArtDiagram diagram = deck.LoadAsRead(out Presentation presentation);
        using (presentation)
        {
            SmartArtShapeProperties empty = diagram.Data.Points[0].ShapeProperties!;
            SmartArtShapeProperties full = diagram.Data.Points[1].ShapeProperties!;

            Assert.AreNotSame(empty, full);
            Assert.AreEqual(full.ReadDetails!.Transform, empty.ReadDetails!.Transform);
            Assert.AreEqual(full.ReadDetails.Geometry!.ToString(), empty.ReadDetails.Geometry!.ToString());
            Assert.AreEqual(full.ReadDetails.Geometry.PropertiesPreserved.IsDefault, empty.ReadDetails.Geometry.PropertiesPreserved.IsDefault);
            Assert.IsNull(empty.Geometry);
            Assert.IsNull(empty.Transform);
        }
    }

    [TestMethod]
    [DataRow("spPr")]
    [DataRow("prSet")]
    public void EmptyElement_WithAnIgnoredAttribute_KeepsItOnItsOwnNode(string element)
    {
        const string Mce = " xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:x=\"urn:test\" mc:Ignorable=\"x\"";
        var deck = new SmartArtDeck { Data = "<dgm:ptLst><dgm:pt modelId=\"1\"><dgm:" + element + Mce + " x:mark=\"1\"/></dgm:pt></dgm:ptLst>" };
        SmartArtDiagram diagram = deck.LoadAsRead(out Presentation presentation);
        using (presentation)
        {
            SmartArtPoint point = diagram.Data.Points[0];
            ModelNode node = element == "spPr" ? point.ShapeProperties! : point.PropertySet!;

            Assert.HasCount(1, node.Preserved);
            Assert.IsFalse(point.HasPreserved);
        }
    }

    [TestMethod]
    public void ReadingTheDrawing_IsNoChange()
    {
        SmartArtDiagram diagram = new SmartArtDeck().LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            long version = presentation.Version;
            _ = diagram.Drawing;

            Assert.AreEqual(version, presentation.Version);
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
        }
    }

    [TestMethod]
    public void ParallelReaders_GetOneDrawingAndOneDefinition()
    {
        SmartArtDiagram diagram = new SmartArtDeck().LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            var found = new (SmartArtDrawing?, LayoutDefinition?)[32];
            Parallel.For(0, found.Length, i => found[i] = (diagram.Drawing, diagram.Definitions!.Layout));

            Assert.HasCount(1, found.Distinct());
            Assert.IsNotNull(found[0].Item1);
        }
    }

    [TestMethod]
    public void Clone_KeepsItsDrawingAndDefinition_WhenTheSourceIsDisposed()
    {
        using var target = Presentation.Create();
        Slide slide = target.Slides.Add(target.Layouts[^1]);
        using (Presentation source = new SmartArtDeck().Load())
        {
            _ = slide.Shapes.Shapes.InsertClone(0, SmartArtDeck.FrameOf(source));
        }

        SmartArtDiagram diagram = ((SmartArtFrame)slide.Shapes.Shapes[0]).Diagram;
        Assert.HasCount(1, diagram.Drawing!.Shapes);
        Assert.IsNotNull(diagram.Definitions!.Layout);
    }
}
