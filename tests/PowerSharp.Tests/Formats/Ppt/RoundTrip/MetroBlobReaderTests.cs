// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Drawing;
using PowerSharp.Tests.Formats.Ppt.Text;
using RoundTripDeck = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>The DrawingML of shapes and their identifiers (T22.13.05, FR-PPT-287, FR-PPT-290, FR-PPT-291).</summary>
[TestClass]
public sealed class MetroBlobReaderTests
{
    private const uint ShapeId = 2051;
    private const int Green = 0x00FF00;

    // 1270000 by 635000 EMU at 635000, 317500: the frame of the binary shape 200..600 and 400..1200 master units.
    private const string Frame = "<a:xfrm><a:off x=\"635000\" y=\"317500\"/><a:ext cx=\"1270000\" cy=\"635000\"/></a:xfrm>";
    private const string Glow = "<a:effectLst><a:glow rad=\"63500\"><a:srgbClr val=\"0000FF\"/></a:glow></a:effectLst>";

    [TestMethod]
    public void Load_ShapeWithGlow_IsTheShapeOfTheDrawingMl()
    {
        using Presentation presentation = Load(Metro("Hello"), Green, "Hello", out string[] codes);

        AutoShape shape = Assert.IsInstanceOfType<AutoShape>(presentation.Slides[0].Shapes.Shapes.Single());
        Assert.AreEqual("Glowing", shape.Name);
        Assert.AreEqual(63500, ((EffectList)shape.Format.Effects!).Glow!.Radius.Emu);
        Assert.AreEqual(PresetShape.RoundRectangle, ((PresetGeometry)shape.Geometry!).Preset);
        Assert.AreEqual(17u, shape.Id, "The identifier is the one in the DrawingML.");
        CollectionAssert.DoesNotContain(codes, "PS2211");
        CollectionAssert.DoesNotContain(codes, "PS2212");
    }

    [TestMethod]
    public void Load_ShapeWithGlow_KeepsThePackageForASave()
    {
        byte[] metro = Metro("Hello");

        using Presentation presentation = Load(metro, Green, "Hello", out _);

        PreservedPayload kept = presentation.Slides[0].Shapes.Shapes.Single().Preserved.Single(
            static payload => payload.LocalName == PreservedRecords.UnmappedPropertiesName);
        Assert.IsGreaterThanOrEqualTo(0, kept.Data.Span.IndexOf(metro), "The properties that a PPT save writes back have the package as it was.");
    }

    [TestMethod]
    public void Load_BinaryShapeThatMoved_HasTheFrameOfTheBinaryShape()
    {
        using Presentation presentation = Load(Metro("Hello"), Green, "Hello", out _, left: 500, right: 1300);

        Shape shape = presentation.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual("Glowing", shape.Name);
        Assert.AreEqual(793750, shape.DeclaredTransform!.Offset!.Value.X.Emu);
    }

    [TestMethod]
    public void Load_ChangedFill_FallsBackToTheBinaryShape()
    {
        using Presentation presentation = Load(Metro("Hello"), 0x0000FF, "Hello", out string[] codes);

        AutoShape shape = Assert.IsInstanceOfType<AutoShape>(presentation.Slides[0].Shapes.Shapes.Single());
        Assert.AreNotEqual("Glowing", shape.Name);
        Assert.IsNull((shape.Format.Effects as EffectList)?.Glow);
        Assert.AreEqual(ColorSpec.FromSrgb(0xFF, 0, 0), ((SolidFill)shape.Format.Fill!).Color);
        CollectionAssert.Contains(codes, "PS2211");
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    [DataRow(Green, "Hello", 400, true, false, DisplayName = "As described")]
    [DataRow(Green, "Hello", 500, false, false, DisplayName = "Moved by an older program")]
    [DataRow(Green, "Changed", 400, false, false, DisplayName = "Other text")]
    [DataRow(0x0000FF, "Hello", 400, false, true, DisplayName = "Other fill")]
    public void Load_TellsTheSaveWhatThePackageIsWorth(int fill, string text, int left, bool isCurrent, bool isRefused)
    {
        using Presentation presentation = Load(Metro("Hello"), fill, text, out _, left: left, right: left + 800);

        Shape shape = presentation.Slides[0].Shapes.Shapes.Single();
        ShapePackageStates states = presentation.PptShapePackages!;
        Assert.AreEqual(isCurrent, states.IsCurrent(shape));
        Assert.AreEqual(isRefused, states.IsRefused(shape));
    }

    [TestMethod]
    public void Load_ChangedText_ReplacesTheTextAlone()
    {
        using Presentation presentation = Load(Metro("Hello"), Green, "Changed", out string[] codes);

        AutoShape shape = Assert.IsInstanceOfType<AutoShape>(presentation.Slides[0].Shapes.Shapes.Single());
        Assert.AreEqual("Glowing", shape.Name);
        Assert.AreEqual("Changed", shape.TextBody!.Paragraphs.Single().Runs.Single().Text);
        CollectionAssert.Contains(codes, "PS2211");
    }

    [TestMethod]
    public void Load_StandInText_HasTheCharactersOfTheBinaryText()
    {
        using Presentation presentation = Load(Metro(" ____"), Green, "Hello", out string[] codes);

        AutoShape shape = Assert.IsInstanceOfType<AutoShape>(presentation.Slides[0].Shapes.Shapes.Single());
        Run run = Assert.IsInstanceOfType<Run>(shape.TextBody!.Paragraphs[0].Items[0]);
        Assert.AreEqual("Hello", run.Text);
        Assert.IsTrue(run.Properties.Bold, "The formatting is that of the DrawingML.");
        CollectionAssert.DoesNotContain(codes, "PS2211");
    }

    [TestMethod]
    public void Load_PictureLargerThanTheShape_HasTheFrameOfTheShape()
    {
        // The binary shape reaches a tenth of the width to the left and to the right, so it is 1.2 times as wide as the shape.
        const string Offsets = "<a:preciseEffectOffsets><a:l n=\"-127000\" d=\"1270000\"/><a:t n=\"0\" d=\"635000\"/><a:r n=\"127000\" d=\"1270000\"/><a:b n=\"0\" d=\"635000\"/></a:preciseEffectOffsets>";
        using Presentation presentation = Load(Metro("Hello", Offsets), Green, "Hello", out _, left: 320, right: 1280);

        DeclaredTransform frame = presentation.Slides[0].Shapes.Shapes.Single().DeclaredTransform!;
        Assert.AreEqual(635000, frame.Offset!.Value.X.Emu);
        Assert.AreEqual(1270000, frame.Extent!.Value.Width.Emu);
    }

    [TestMethod]
    [DataRow("not a package")]
    [DataRow("")]
    public void Load_DamagedPackage_ReportsItAndUsesTheBinaryShape(string content)
    {
        using Presentation presentation = Load(System.Text.Encoding.ASCII.GetBytes(content.PadRight(8)), Green, "Hello", out string[] codes);

        Assert.AreNotEqual("Glowing", presentation.Slides[0].Shapes.Shapes.Single().Name);
        CollectionAssert.Contains(codes, "PS2212");
    }

    [TestMethod]
    public void Load_ShapeWithDocumentType_IsNotRead()
    {
        byte[] metro = RoundTripPackages.Metro("<!DOCTYPE p [<!ENTITY e \"x\">]><p:sp " + RoundTripPackages.Namespaces + ">&e;</p:sp>");

        using Presentation presentation = Load(metro, Green, "Hello", out string[] codes);

        Assert.AreNotEqual("Glowing", presentation.Slides[0].Shapes.Shapes.Single().Name);
        CollectionAssert.Contains(codes, "PS2212");
    }

    [TestMethod]
    public void Load_ShapeIdentifiers_AreRestoredWhereTheyAreUnique()
    {
        var deck = new RoundTripDeck();
        deck.AddSlide(
            256,
            RoundTripDeck.SlideAtom(7, RoundTripDeck.MasterId, 7),
            null,
            RoundTripDeck.Drawing(
                RoundTripDeck.Shape(2049, 0, 0, 10, 10, clientData: RoundTripPackages.Number32(0x041F, 40)),
                RoundTripDeck.Shape(2050, 0, 0, 10, 10, clientData: RoundTripPackages.Number32(0x041F, 41)),
                RoundTripDeck.Shape(2051, 0, 0, 10, 10, clientData: RoundTripPackages.Number32(0x041F, 41))));

        using Presentation presentation = deck.Load();

        uint[] ids = [.. presentation.Slides[0].Shapes.Shapes.Select(static shape => shape.Id)];
        Assert.AreEqual(40u, ids[0]);
        Assert.AreNotEqual(41u, ids[1]);
        Assert.AreNotEqual(41u, ids[2]);
        Assert.AreNotEqual(ids[1], ids[2]);
    }

    [TestMethod]
    public void Load_DeckOfPowerPoint_HasTheEffectsOfItsConversion()
    {
        using Presentation actual = PptCorpus.Load("ppt-round-trip");
        using Presentation expected = PptCorpus.Load("ppt-round-trip-converted");
        ShapeCollection read = actual.Slides[7].Shapes.Shapes;
        ShapeCollection shapes = expected.Slides[7].Shapes.Shapes;

        Assert.IsNotNull(((EffectList)read.OfType<AutoShape>().Single(static shape => shape.Name == "Glow").Format.Effects!).Glow);
        PptText.AssertSequence([.. read.Select(Describe)], [.. shapes.Select(Describe)]);
    }

    private static string Describe(Shape shape)
    {
        return shape.Name + " " + shape.Kind + " " + shape.GetEffectiveFrame().Value + " " + string.Join("/", (shape as AutoShape)?.TextBody?.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Text) ?? []);
    }

    private static byte[] Metro(string text, string downRevision = "")
    {
        return RoundTripPackages.Metro(
            "<p:sp " + RoundTripPackages.Namespaces + "><p:nvSpPr><p:cNvPr id=\"17\" name=\"Glowing\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + Frame
            + "<a:prstGeom prst=\"roundRect\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill><a:ln><a:noFill/></a:ln>" + Glow
            + "</p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr b=\"1\"/><a:t>" + text + "</a:t></a:r></a:p></p:txBody></p:sp>",
            downRevision);
    }

    // The colors of the binary format have red in the lowest byte.
    private static Presentation Load(byte[] metro, int fill, string text, out string[] codes, int left = 400, int right = 1200)
    {
        byte[] shape = DrawingFixture.ShapeRecord(
            1,
            ShapeId,
            DrawingFixture.HaveAnchorFlag | DrawingFixture.HaveTypeFlag,
            [(0x0181, fill), (0x01BF, 0x00100010), (0x01FF, 0x00080000)],
            DrawingFixture.Table(0xF122, (0x03A9, metro)),
            DrawingFixture.Anchor(left, 200, right, 600),
            PptRecords.Container(0xF00D, 0, PptText.Header(4), PptText.Bytes(text)));
        var deck = new RoundTripDeck();
        deck.AddSlide(256, RoundTripDeck.SlideAtom(7, RoundTripDeck.MasterId, 7), null, RoundTripDeck.Drawing(shape));
        Presentation presentation = deck.Load();
        codes = deck.Codes;
        return presentation;
    }
}
