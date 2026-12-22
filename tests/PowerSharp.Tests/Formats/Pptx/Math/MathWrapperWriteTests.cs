// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// The block around shapes with math and its picture fallback (T19.04.02, SR-MTH-005, SR-MTH-006, SR-MTH-008). The expected fallback has the structure of the one that PowerPoint 16.0 (build 20625) wrote for a
/// rotated rounded rectangle with a shadow and a style, without what is particular to that file: identifiers, positions and the language of the space.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-005")]
[Requirement("SR-MTH-006")]
[Requirement("SR-MTH-008")]
public sealed class MathWrapperWriteTests
{
    private const string Locks = "<a:spLocks noRot=\"1\" noChangeAspect=\"1\" noMove=\"1\" noResize=\"1\" noEditPoints=\"1\" noAdjustHandles=\"1\" noChangeArrowheads=\"1\" noChangeShapeType=\"1\" noTextEdit=\"1\"/>";
    private const string Shadow = "<a:effectLst><a:outerShdw blurRad=\"63500\" dist=\"37357\" dir=\"2700000\" rotWithShape=\"0\"><a:srgbClr val=\"000000\"/></a:outerShdw></a:effectLst>";
    private const string Rotated = "<a:xfrm rot=\"600000\"><a:off x=\"635000\" y=\"508000\"/><a:ext cx=\"3810000\" cy=\"1016000\"/></a:xfrm><a:prstGeom prst=\"roundRect\"><a:avLst/></a:prstGeom>";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    [TestMethod]
    public void APictureFallback_HasTheStructureOfPowerPoint()
    {
        const string NonVisual = "<p:cNvPr id=\"2\" name=\"Styled\" descr=\"alt\"/>";
        const string Style = "<p:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
            + "<a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></p:style>";
        string shape = "<p:sp><p:nvSpPr>" + NonVisual + "<p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + Rotated + "<a:solidFill><a:srgbClr val=\"FFFF00\"/></a:solidFill>" + Shadow + "</p:spPr>" + Style
            + "<p:txBody><a:bodyPr anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr algn=\"ctr\"/>" + MathDeck.Zone + "</a:p></p:txBody></p:sp>";
        using Presentation deck = MathDeck.Load(shape, out _);
        deck.Slides[0].Name = "changed";
        var service = new FakeMathSnapshots(FakeMathSnapshots.Png);
        var sink = new RecordingDiagnosticsSink();

        byte[] package = MathDeck.Save(deck, FakeMathSnapshots.Options(null, service, sink));

        XElement block = MathDeck.Blocks(package).Single();
        XElement fallback = MathDeck.Fallback(block);
        string id = fallback.Descendants(MathDeck.A("blip")).Single().Attribute(s_r + "embed")!.Value;
        MathDeck.AssertSame(
            MathDeck.Parse(
                "<p:sp><p:nvSpPr>" + NonVisual + "<p:cNvSpPr>" + Locks + "</p:cNvSpPr><p:nvPr/></p:nvSpPr><p:spPr>" + Rotated + "<a:blipFill><a:blip r:embed=\"" + id
                + "\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>" + Shadow + "</p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr><a:noFill/></a:rPr><a:t> </a:t></a:r></a:p></p:txBody></p:sp>"),
            fallback);
        XElement choice = block.Elements().First();
        Assert.AreEqual("a14", choice.Attribute("Requires")!.Value);
        Assert.AreEqual(OmmlReadHarness.A14, choice.GetNamespaceOfPrefix("a14")!.NamespaceName);
        MathDeck.AssertSame(MathDeck.Parse(shape), choice.Elements().Single());
        CollectionAssert.AreEqual(FakeMathSnapshots.Png, Target(package, id));
        Assert.AreEqual("Styled@192", service.Requests.Single());
        Assert.AreEqual(1, sink.Codes.Count(static code => code.ToString() == "PS1903"));
    }

    [TestMethod]
    public void TheSamePicture_GetsOnePart()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Shape(MathDeck.Zone) + MathDeck.Shape(MathDeck.Zone, 3), out _);
        deck.Slides[0].Name = "changed";

        byte[] package = MathDeck.Save(deck, FakeMathSnapshots.Options(MathFallbackPolicy.Picture, new FakeMathSnapshots(FakeMathSnapshots.Png)));

        Assert.HasCount(2, MathDeck.Blocks(package));
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        Assert.AreEqual(1, zip.Entries.Count(static entry => entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal) && ReadAll(entry).AsSpan().SequenceEqual(FakeMathSnapshots.Png)));
    }

    [TestMethod]
    public void AnUnchangedFallback_StaysVerbatim_WithItsPicture()
    {
        string block = MathDeck.Block(MathDeck.Shape(MathDeck.Zone), MathDeck.PictureFallback());
        using Presentation deck = MathDeck.Load(block, out _);
        deck.Slides[0].Name = "changed";
        var service = new FakeMathSnapshots(FakeMathSnapshots.Png);

        byte[] package = MathDeck.Save(deck, FakeMathSnapshots.Options(null, service));

        MathDeck.AssertSame(MathDeck.Parse(block), MathDeck.Blocks(package).Single());
        Assert.HasCount(0, service.Requests);
    }

    [TestMethod]
    public void AMovedShape_KeepsItsPicture_AndMovesIt()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone), MathDeck.PictureFallback()), out _);
        var shape = (AutoShape)deck.Slides[0].Shapes.Descendants().Single();
        shape.Name = "Renamed";

        XElement fallback = MathDeck.Fallback(MathDeck.Blocks(MathDeck.Save(deck)).Single());

        MathDeck.AssertSame(MathDeck.Parse(MathDeck.PictureFallback(name: "Renamed")), fallback);
    }

    [TestMethod]
    public void ChangedMath_NeverKeepsItsOldPicture()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone), MathDeck.PictureFallback()), out _);
        MathDeck.Edit(MathDeck.Items(deck).Single());
        var sink = new RecordingDiagnosticsSink();

        byte[] package = MathDeck.Save(deck, FakeMathSnapshots.Options(null, new FakeMathSnapshots(FakeMathSnapshots.Png), sink));

        XElement fallback = MathDeck.Fallback(MathDeck.Blocks(package).Single());
        string id = fallback.Descendants(MathDeck.A("blip")).Single().Attribute(s_r + "embed")!.Value;
        CollectionAssert.AreEqual(FakeMathSnapshots.Png, Target(package, id));
        CollectionAssert.DoesNotContain(sink.Codes.Select(static code => code.ToString()).ToArray(), "PS0905");
    }

    [TestMethod]
    public void MathInAGroup_IsWrappedInTheGroup()
    {
        string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"5\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + MathDeck.Shape(MathDeck.Zone) + MathDeck.Shape("<a:r><a:t>x</a:t></a:r>", 3) + "</p:grpSp>";
        using Presentation deck = MathDeck.Load(group, out _);
        deck.Slides[0].Name = "changed";

        XElement block = MathDeck.Blocks(MathDeck.Save(deck)).Single();

        Assert.AreEqual("grpSp", block.Parent!.Name.LocalName);
        Assert.HasCount(1, block.ElementsAfterSelf());
    }

    [TestMethod]
    public void ANewEquation_IsWrapped_AndReadBack()
    {
        using Presentation deck = MathDeck.Load(string.Empty, out _);
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(Length.FromCentimeters(1), Length.FromCentimeters(1), Length.FromCentimeters(8), Length.FromCentimeters(2)), "Let ");
        shape.TextBody!.Paragraphs[0].InsertItem(1, MathItem.FromLatex("\\frac{a}{b}"));

        byte[] package = MathDeck.Save(deck);

        Assert.HasCount(1, MathDeck.Blocks(package));
        using Presentation read = MathDeck.Load(package, out RecordingDiagnosticsSink sink);
        Assert.IsInstanceOfType<MathFraction>(((MathZone)MathDeck.Items(read).Single().Content).Nodes.Single());
        CollectionAssert.DoesNotContain(sink.Codes.Select(static code => code.ToString()).ToArray(), "PS1902");
    }

    [TestMethod]
    public void AShapeThatLostItsMath_GetsAFallbackWithItsText()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone + "<a:r><a:t>tail</a:t></a:r>"), MathDeck.PictureFallback()), out _);
        ((AutoShape)deck.Slides[0].Shapes.Descendants().Single()).TextBody!.Paragraphs[0].RemoveItemAt(0);

        XElement block = MathDeck.Blocks(MathDeck.Save(deck, FakeMathSnapshots.Options(MathFallbackPolicy.None))).Single();

        MathDeck.AssertSame(MathDeck.Parse(MathDeck.Shape("<a:r><a:t>tail</a:t></a:r>")), MathDeck.Fallback(block));
    }

    private static byte[] Target(byte[] package, string id)
    {
        XElement relationship = XDocument.Parse(MathDeck.PartText(package, "ppt/slides/_rels/slide1.xml.rels")).Root!.Elements().Single(element => element.Attribute("Id")!.Value == id);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return ReadAll(zip.GetEntry("ppt" + relationship.Attribute("Target")!.Value[2..])!);
    }

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnEquationInABlockOfTheParagraph_IsSaved_AndIsLinearTextInTheFallback(bool isEdited)
    {
        string inner = MathDeck.Block(MathDeck.Zone, "<a:r><a:t>old</a:t></a:r>");
        using Presentation deck = MathDeck.Load(MathDeck.Shape("<a:r><a:t>x </a:t></a:r>" + inner), out _);
        if (isEdited)
        {
            MathDeck.Edit(MathDeck.Items(deck).Single());
        }

        ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).Name = "Changed";
        byte[] saved = MathDeck.Save(deck);

        XElement block = MathDeck.Tree(saved).Elements(XName.Get("AlternateContent", MathDeck.Mc)).Single();
        XElement choice = block.Element(XName.Get("Choice", MathDeck.Mc))!;
        XElement fallback = MathDeck.Fallback(block);
        string numerator = isEdited ? "c" : "a";
        Assert.AreEqual(numerator + "b", string.Concat(choice.Descendants(XName.Get("t", OmmlReadHarness.M)).Select(static t => t.Value)));
        Assert.IsFalse(fallback.Descendants().Any(static e => e.Name.LocalName is "m" or "AlternateContent"));
        Assert.AreEqual("x " + numerator + "/b", string.Concat(fallback.Descendants(MathDeck.A("t")).Select(static t => t.Value)).Normalize(System.Text.NormalizationForm.FormKC));
    }
}
