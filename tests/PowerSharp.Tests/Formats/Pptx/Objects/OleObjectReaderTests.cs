// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>The Office 2010 form of embedded and linked objects (T15.07.02). The markup has the form that PowerPoint writes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MED-020")]
[Requirement("SR-MED-023")]
public sealed class OleObjectReaderTests
{
    private const string Embedding = "ppt/embeddings/oleObject1.bin";
    private const string OleType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject";
    private const string Picture =
        "<p:pic><p:nvPicPr><p:cNvPr id=\"0\" name=\"\" title=\"Sheet\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdPic\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
        + "<p:spPr><a:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly byte[] s_compound = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 1, 2, 3];

    internal static byte[] Deck(string child = "<p:embed followColorScheme=\"full\"/>", string? picture = Picture, byte[]? data = null, string? link = null, string attributes = "")
    {
        string open = $"<p:oleObj {attributes} name=\"Sheet_x0041_\" r:id=\"rIdOle\" imgW=\"500\" imgH=\"600\" progId=\"Excel.Sheet.12\" showAsIcon=\"1\">{child}";
        string shape =
            "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"Object 3\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"4000\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/presentationml/2006/ole\"><mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\">"
            + $"<mc:Choice xmlns:v=\"urn:schemas-microsoft-com:vml\" Requires=\"v\">{open}</p:oleObj></mc:Choice><mc:Fallback>{open}{picture}</p:oleObj></mc:Fallback></mc:AlternateContent></a:graphicData></a:graphic></p:graphicFrame>";
        string relationship = link is null ? ObjectDecks.Relationship("rIdOle", OleType, "../embeddings/oleObject1.bin") : ObjectDecks.Relationship("rIdOle", OleType, link, isExternal: true);
        (string, string, byte[]) image = ("ppt/media/ole1.png", "image/png", ObjectDecks.Png);
        return ObjectDecks.WithShapes(
            ObjectDecks.Plain(out _, out _),
            shape,
            relationship + ObjectDecks.Relationship("rIdPic", ObjectDecks.ImageType, "../media/ole1.png"),
            link is null ? [image, (Embedding, "application/vnd.openxmlformats-officedocument.oleObject", data ?? s_compound)] : [image]);
    }

    private static OleObjectFrame Frame(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
    }

    private static XElement[] Objects(byte[] package)
    {
        return [.. ObjectDecks.Xml(package, ObjectDecks.Slide1).Descendants(s_p + "oleObj")];
    }

    [TestMethod]
    public void EmbeddedObject_IsReadFromTheBranchWithThePicture()
    {
        OleObjectFrame frame = Frame(ObjectDecks.Load(Deck()));

        Assert.AreEqual((4u, "Object 3"), (frame.Id, frame.Name));
        Assert.AreEqual("Excel.Sheet.12", frame.ProgId);
        Assert.AreEqual("SheetA", frame.ObjectName);
        Assert.IsTrue(frame.DisplayAsIcon);
        Assert.IsFalse(frame.IsPreviewStale);
        Assert.AreEqual(OleColorScheme.Full, frame.FollowColorScheme);
        Assert.AreEqual(new Size2D(new Length(500), new Length(600)), frame.ImageSize);
        Assert.AreEqual("Sheet", frame.PreviewTitle);
        Assert.IsNotNull(frame.Preview?.Blip.Image);
        OleEmbeddedData data = Assert.IsInstanceOfType<EmbeddedOle>(frame.Source).Data;
        Assert.AreEqual(OleDataKind.CompoundFile, data.Kind);
        Assert.AreEqual(BlobId.Compute(s_compound), data.Data);
    }

    [TestMethod]
    [DataRow(new byte[] { 0x50, 0x4B, 3, 4, 0, 0, 0, 0 }, OleDataKind.OoxmlPackage)]
    [DataRow(new byte[] { 0x50, 0x4B, 3, 4 }, OleDataKind.OoxmlPackage)]
    [DataRow(new byte[] { 0xD0, 0xCF, 0x11 }, OleDataKind.Unknown)]
    [DataRow(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, OleDataKind.Unknown)]
    [DataRow(new byte[0], OleDataKind.Unknown)]
    public void Kind_ComesFromTheFirstBytes(byte[] data, OleDataKind expected)
    {
        Assert.AreEqual(expected, OleObjectReader.DetectKind(new MemoryStream(data)));
    }

    [TestMethod]
    [DataRow("<p:link updateAutomatic=\"1\"/>", true)]
    [DataRow("<p:link/>", false)]
    public void LinkedObject_KeepsItsTarget(string child, bool updates)
    {
        LinkedOle link = Assert.IsInstanceOfType<LinkedOle>(Frame(ObjectDecks.Load(Deck(child, link: "file:///D:/data/book.xlsx!Sheet1"))).Source);

        Assert.AreEqual("file:///D:/data/book.xlsx!Sheet1", link.Target.OriginalString);
        Assert.AreEqual(updates, link.UpdateAutomatically);
    }

    [TestMethod]
    public void UneditedObject_IsWrittenAsItWas_WhenItsSlideChanges()
    {
        byte[] deck = Deck(attributes: "foo:bar=\"1\" xmlns:foo=\"urn:foo\"");
        Presentation presentation = ObjectDecks.Load(deck);
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(new Point2D(new Length(1), new Length(2)), new Size2D(new Length(3), new Length(4))), "new");

        byte[] saved = ObjectDecks.Save(presentation);

        XName data = s_a + "graphicData";
        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, data), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, data));
        CollectionAssert.AreEqual(s_compound, ObjectDecks.Part(saved, Embedding));
    }

    [TestMethod]
    public void EditedObject_IsPatchedInBothBranches()
    {
        Presentation presentation = ObjectDecks.Load(Deck(attributes: "foo:bar=\"1\" xmlns:foo=\"urn:foo\""));
        OleObjectFrame frame = Frame(presentation);
        frame.ProgId = "Excel.Sheet.8";
        frame.ObjectName = "New";
        frame.FollowColorScheme = OleColorScheme.TextAndBackground;
        frame.ImageSize = null;
        frame.PreviewTitle = null;
        frame.Transform = frame.Transform! with { Extent = new Size2D(new Length(70), new Length(80)) };

        byte[] saved = ObjectDecks.Save(presentation);

        XElement[] objects = Objects(saved);
        Assert.HasCount(2, objects);
        foreach (XElement element in objects)
        {
            Assert.AreEqual("Excel.Sheet.8", element.Attribute("progId")!.Value);
            Assert.AreEqual("New", element.Attribute("name")!.Value);
            Assert.AreEqual("1", element.Attribute("showAsIcon")!.Value);
            Assert.AreEqual("1", element.Attribute(XName.Get("bar", "urn:foo"))!.Value);
            Assert.IsNull(element.Attribute("imgW"));
            Assert.AreEqual("textAndBackground", element.Element(s_p + "embed")!.Attribute("followColorScheme")!.Value);
        }

        Assert.IsNull(objects[0].Element(s_p + "pic"));
        XElement picture = objects[1].Element(s_p + "pic")!;
        Assert.IsNull(picture.Descendants(s_p + "cNvPr").Single().Attribute("title"));
        Assert.AreEqual("70", picture.Descendants(s_a + "ext").Single().Attribute("cx")!.Value);
        Assert.AreEqual("1000", picture.Descendants(s_a + "off").Single().Attribute("x")!.Value);
        CollectionAssert.AreEqual(s_compound, ObjectDecks.Part(saved, Embedding));
        OleObjectFrame again = Frame(ObjectDecks.Load(saved));
        Assert.AreEqual(("New", OleColorScheme.TextAndBackground), (again.ObjectName, again.FollowColorScheme));
        Assert.IsNotNull(again.Preview?.Blip.Image);
    }

    [TestMethod]
    public void Preview_CanBeRemovedAndSet()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        PictureFill preview = Frame(presentation).Preview!;
        Frame(presentation).Preview = null;
        byte[] without = ObjectDecks.Save(presentation);
        Assert.IsEmpty(ObjectDecks.Xml(without, ObjectDecks.Slide1).Descendants(s_p + "pic"));

        Frame(presentation).Preview = preview;
        Assert.IsNotNull(Frame(ObjectDecks.Load(ObjectDecks.Save(presentation))).Preview?.Blip.Image);

        // A file without a picture gets one, in the branch for it alone.
        var sink = new CollectingDiagnosticsSink();
        Presentation bare = ObjectDecks.Load(Deck(picture: null), sink);
        Assert.IsNull(Frame(bare).Preview);
        Assert.ContainsSingle(sink.Diagnostics.Where(static item => item.Code.ToString() == "PS1505"));
        PresentationImage image = bare.Images.Add(ObjectDecks.Png);
        Frame(bare).Preview = preview with { Blip = new Blip(image.Reference) };
        XElement[] objects = Objects(ObjectDecks.Save(bare));
        Assert.IsNull(objects[0].Element(s_p + "pic"));
        Assert.AreEqual("4000", objects[1].Descendants(s_a + "ext").Single().Attribute("cy")!.Value);
    }

    [TestMethod]
    public void ObjectWithoutItsPart_StaysAsItIs()
    {
        byte[] deck = ObjectDecks.Edit(Deck(), static slide => slide.Replace("rIdOle", "rIdGone", StringComparison.Ordinal));

        Presentation presentation = ObjectDecks.Load(deck);

        Assert.IsEmpty(presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>());
        Assert.ContainsSingle(presentation.Slides[0].Shapes.Shapes.OfType<UnknownGraphicFrame>());
    }

    [TestMethod]
    public void CloneOnAnotherSlide_KeepsTheObject()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        OleObjectFrame copy = presentation.Slides[1].Shapes.Shapes.InsertClone(0, Frame(presentation));
        copy.ObjectName = "Copy";

        Presentation again = ObjectDecks.Load(ObjectDecks.Save(presentation));

        OleObjectFrame[] frames = [.. again.Slides.SelectMany(static slide => slide.Shapes.Shapes.OfType<OleObjectFrame>())];
        Assert.HasCount(2, frames);
        Assert.AreEqual("Copy SheetA", string.Join(' ', frames.Select(static frame => frame.ObjectName).Order(StringComparer.Ordinal)));
        Assert.IsTrue(Array.TrueForAll(frames, static frame => ((EmbeddedOle)frame.Source).Data.Data == BlobId.Compute(s_compound)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void DeckOfPowerPoint_IsReadAndKept()
    {
        byte[] deck = ObjectDecks.Fixture("ole-embedded");
        Presentation presentation = ObjectDecks.Load(deck);
        OleObjectFrame[] frames = [.. presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>()];

        Assert.AreEqual("Embedded deck|Icon deck", string.Join('|', frames.Select(static frame => frame.Name)));
        Assert.AreEqual("False|True", string.Join('|', frames.Select(static frame => frame.DisplayAsIcon)));
        foreach (OleObjectFrame frame in frames)
        {
            Assert.AreEqual("PowerPoint.Show.12", frame.ProgId);
            Assert.AreEqual(OleDataKind.OoxmlPackage, ((EmbeddedOle)frame.Source).Data.Kind);
            Assert.IsNotNull(frame.Preview?.Blip.Image);
        }

        frames[0].ObjectName = "Deck";
        byte[] saved = ObjectDecks.Save(presentation);
        const string part = "ppt/embeddings/Microsoft_PowerPoint_Presentation.pptx";
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, part), ObjectDecks.Part(saved, part));
        Assert.AreEqual("Deck Deck Presentation Presentation", string.Join(' ', Objects(saved).Select(static element => element.Attribute("name")!.Value)));
    }
}
