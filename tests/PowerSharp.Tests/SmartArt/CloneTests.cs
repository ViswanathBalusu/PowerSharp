// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.Tests.SmartArt;

/// <summary>Copies of a diagram in its presentation and in another one (T18.27.04, FR-SMA-243).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-243")]
public sealed class CloneTests
{
    private const string Picture = "<a:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>";
    private static readonly string[] s_kinds = ["colors", "data", "drawing", "layout", "quickStyle"];

    [TestMethod]
    [DataRow(false, DisplayName = "within the presentation")]
    [DataRow(true, DisplayName = "between presentations")]
    public void Frame_IsCopiedWithItsPartsAndImages(bool isImport)
    {
        using Presentation source = Deck();
        using Presentation target = isImport ? Target() : Deck();
        SmartArtFrame original = SmartArtDeck.FrameOf(isImport ? source : target);

        SmartArtFrame clone = target.Slides[1].Shapes.Shapes.InsertClone(0, original);

        Check(original, clone, target);
        var saved = SavedDeck.Save(target);
        var before = SavedDeck.Save(source);
        Assert.AreEqual(string.Empty, saved.Codes);
        string number = isImport ? "1" : "2";
        Assert.AreEqual(string.Join(' ', isImport ? s_kinds.Select(static kind => kind + "1") : s_kinds.SelectMany(static kind => new[] { kind + "1", kind + "2" })), saved.Diagrams);
        foreach (string kind in s_kinds.Except(["data"]))
        {
            CollectionAssert.AreEqual(before.Bytes("ppt/diagrams/" + kind + "1.xml"), saved.Bytes("ppt/diagrams/" + kind + number + ".xml"), kind);
        }

        // The relationships of the copies lead from the new parts to the one image.
        foreach (string part in (string[])["data", "drawing"])
        {
            (string type, string image) = saved.Relationships("ppt/diagrams/" + part + number + ".xml").Values.Single();
            Assert.AreEqual("image", type);
            CollectionAssert.AreEqual(SmartArtDeck.Png(1), saved.Bytes("ppt/" + image[(image.StartsWith("../", StringComparison.Ordinal) ? 3 : 5)..]));
        }

        (string Type, string Target)[] page = [.. saved.Relationships("ppt/slides/slide2.xml").Values.Where(static relationship => relationship.Type.StartsWith("diagram", StringComparison.Ordinal))];
        Assert.HasCount(5, page);
        Assert.IsTrue(page.All(relationship => relationship.Target.EndsWith(number + ".xml", StringComparison.Ordinal)));

        using Presentation reloaded = PageRoundTrip.Load(saved.Package);
        Check(original, (SmartArtFrame)reloaded.Slides[1].Shapes.Shapes[0], reloaded);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void OtherThemeFontsOfTheTarget_MakeTheDrawingStale(bool isImport, bool hasOtherFonts)
    {
        using Presentation source = Deck();
        using Presentation target = isImport ? Target() : Deck();
        SmartArtFrame original = SmartArtDeck.FrameOf(isImport ? source : target);
        Slide page = target.Slides[1];
        page.ThemeOverride = new ThemeOverride { Fonts = hasOtherFonts ? OtherFonts(original) : FontsOf(original) };

        SmartArtFrame clone = page.Shapes.Shapes.InsertClone(0, original);

        Assert.AreEqual(hasOtherFonts ? SmartArtDrawingState.Stale : SmartArtDrawingState.Fresh, clone.Diagram.DrawingState);
        Assert.AreEqual(SmartArtDrawingState.Fresh, original.Diagram.DrawingState);
        Assert.AreEqual(hasOtherFonts ? "PS1806" : string.Empty, SavedDeck.Save(target).Codes);
    }

    [TestMethod]
    public void Edit_OfTheCopy_LeavesTheOriginal()
    {
        using Presentation presentation = Deck();
        SmartArtFrame original = SmartArtDeck.FrameOf(presentation);
        SmartArtFrame clone = presentation.Slides[1].Shapes.Shapes.InsertClone(0, original);

        clone.Diagram.Nodes[0].SetText("changed");
        _ = clone.Diagram.AddNode("new");

        Assert.AreEqual("Node", original.Diagram.Nodes.Single().Text.GetPlainText());
        Assert.AreEqual(SmartArtDrawingState.Fresh, original.Diagram.DrawingState);
        Assert.AreEqual(string.Empty, string.Join("; ", SmartArtInvariants.Check(clone.Diagram)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Slide_IsImported_AndFollowsTheFontsOfItsMaster(bool hasOtherFonts)
    {
        using Presentation source = Deck();
        using Presentation target = Target();
        SmartArtFrame original = SmartArtDeck.FrameOf(source);
        SetFonts(target.Masters[0], original, hasOtherFonts);

        Slide matched = target.Importer.ImportSlides(source, [source.Slides[0]], 0).Slides[0];
        Slide kept = target.Importer.ImportSlides(source, [source.Slides[0]], 0, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting }).Slides[0];

        Assert.AreEqual(hasOtherFonts ? SmartArtDrawingState.Stale : SmartArtDrawingState.Fresh, StateOf(matched));
        Assert.AreEqual(SmartArtDrawingState.Fresh, StateOf(kept));
        Assert.AreEqual(original.Diagram.Nodes[0].Key, ((SmartArtFrame)matched.Shapes.Shapes[0]).Diagram.Nodes[0].Key);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Frame_ThatMovesToAnotherPage_FollowsItsFonts(bool hasOtherFonts)
    {
        using var presentation = Presentation.Create();
        (Slide home, SmartArtFrame frame) = AddDiagram(presentation);
        Slide other = presentation.Slides.Add(home.Layout!);
        other.ThemeOverride = new ThemeOverride { Fonts = hasOtherFonts ? OtherFonts(frame) : FontsOf(frame) };
        GroupShape group = home.Shapes.Group([frame, home.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, default)]);

        group.MoveTo(other.Shapes.Shapes, 0);

        Assert.AreEqual(hasOtherFonts ? SmartArtDrawingState.Stale : SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OtherMasterOfTheLayout_CountsByItsFonts(bool hasOtherFonts)
    {
        using var presentation = Presentation.Create();
        (Slide home, SmartArtFrame frame) = AddDiagram(presentation);
        SlideMaster second = presentation.Masters.AddClone(presentation.Masters[0]);
        SetFonts(second, frame, hasOtherFonts);
        SmartArtDrawingState expected = hasOtherFonts ? SmartArtDrawingState.Stale : SmartArtDrawingState.Fresh;
        SlideLayout layout = presentation.Masters[0].Layouts[^1];
        SmartArtFrame onLayout = layout.Shapes.Shapes.InsertClone(0, frame);
        Assert.AreEqual(SmartArtDrawingState.Fresh, onLayout.Diagram.DrawingState);

        SlideLayout copy = second.Layouts.AddClone(layout);
        Assert.AreEqual(expected, StateOf(copy));
        Assert.AreEqual(SmartArtDrawingState.Fresh, onLayout.Diagram.DrawingState);

        layout.MoveToMaster(second);
        Assert.AreEqual(expected, onLayout.Diagram.DrawingState);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);

        home.Layout = copy;
        Assert.AreEqual(expected, frame.Diagram.DrawingState);
    }

    private static (Slide Slide, SmartArtFrame Frame) AddDiagram(Presentation presentation)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var frame = new SmartArtFrame { Name = "Diagram" };
        frame.Diagram.Load(new SmartArtDrawing([]));
        slide.Shapes.Shapes.Insert(0, frame);
        return (slide, frame);
    }

    private static SmartArtDrawingState StateOf(SlideBase page)
    {
        return ((SmartArtFrame)page.Shapes.Shapes[0]).Diagram.DrawingState;
    }

    // Gives a master the fonts of the page of a shape, or others.
    private static void SetFonts(SlideMaster master, Shape shape, bool hasOtherFonts)
    {
        FontScheme fonts = hasOtherFonts ? OtherFonts(shape) : FontsOf(shape);
        master.Theme.Fonts.Major.Latin = fonts.Major.Latin;
        master.Theme.Fonts.Minor.Latin = fonts.Minor.Latin;
    }

    private static FontScheme FontsOf(Shape shape)
    {
        return ((SlideBase)shape.Tree!.Parent!).GetEffectiveTheme().Fonts.Clone();
    }

    private static FontScheme OtherFonts(Shape shape)
    {
        FontScheme fonts = FontsOf(shape);
        fonts.Minor.Latin = new ThemeFont("Another");
        return fonts;
    }

    private static void Check(SmartArtFrame original, SmartArtFrame clone, Presentation owner)
    {
        Assert.AreEqual(("Diagram", "alt"), (clone.Name, clone.AltText));
        Assert.AreEqual(SmartArtDrawingState.Fresh, clone.Diagram.DrawingState);
        Assert.AreEqual(Ids(original), Ids(clone));
        Assert.AreEqual(original.Diagram.Nodes.Single().Key, clone.Diagram.Nodes.Single().Key);
        Assert.AreEqual("Node", clone.Diagram.Nodes.Single().Text.GetPlainText());
        Assert.HasCount(1, clone.Diagram.Drawing!.Shapes);
        foreach (Fill? fill in (Fill?[])[clone.Diagram.Data.Points[1].ShapeProperties!.Fill, clone.Diagram.Drawing.Shapes[0].Properties.Format.Fill])
        {
            Assert.IsNotNull(owner.Images.Find(((PictureFill)fill!).Blip.Image!.Value));
        }

        static string Ids(SmartArtFrame frame)
        {
            return string.Join(' ', frame.Diagram.Data.Points.Select(static point => point.ModelId).Concat(frame.Diagram.Data.Connections.Select(static connection => connection.ModelId)));
        }
    }

    private static Presentation Deck()
    {
        return new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"><dgm:spPr>" + Picture + "</dgm:spPr><dgm:t><a:bodyPr/><a:p><a:r><a:t>Node</a:t></a:r></a:p></dgm:t></dgm:pt>"
                + SmartArtDeck.Transitions + "</dgm:ptLst><dgm:cxnLst>" + SmartArtDeck.Connection + "</dgm:cxnLst>" + SmartArtDeck.Link,
            Shapes = "<dsp:sp modelId=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr>" + Picture + "</dsp:spPr></dsp:sp>",
            Relate = static (data, drawing) =>
            {
                _ = data.AddRelationship(RepairDeck.R + "/image", "../media/image1.png", id: "rId1");
                _ = drawing.AddRelationship(RepairDeck.R + "/image", "../media/image1.png", id: "rId1");
            },
        }.Load();
    }

    private static Presentation Target()
    {
        return PageRoundTrip.Load(new RepairDeck().Build().Build());
    }
}
