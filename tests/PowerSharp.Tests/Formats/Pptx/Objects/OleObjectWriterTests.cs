// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>Objects that were made in memory and objects with a new source (T15.07.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MED-024")]
[Requirement("SR-MED-026")]
[Requirement("FR-MED-091")]
public sealed class OleObjectWriterTests
{
    private const string OleType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject";
    private const string PackageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/package";

    private static readonly byte[] s_compound = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 9, 8, 7];
    private static readonly byte[] s_package = [0x50, 0x4B, 3, 4, 5, 6, 7, 8];
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace s_mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private static readonly string[] s_attributes = ["progId", "name", "showAsIcon", "imgW", "imgH"];
    private static readonly string[] s_children = ["embed", "pic"];
    private static readonly string[] s_numbered = ["ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx", "ppt/embeddings/oleObject1.bin", "ppt/embeddings/oleObject2.bin"];

    [TestMethod]
    public void NewObject_IsWrittenInTheOffice2010Form_AndReadBack()
    {
        using var presentation = Presentation.Create();
        OleObjectFrame frame = Add(presentation, s_compound, OleDataKind.CompoundFile);
        frame.ProgId = "Package";
        frame.ObjectName = "Packager";
        frame.DisplayAsIcon = true;
        frame.FollowColorScheme = OleColorScheme.Full;
        frame.ImageSize = new Size2D(new Length(500), new Length(600));
        frame.Preview = new PictureFill(new Blip(presentation.Images.Add(ObjectDecks.Png).Reference), null, new StretchMode(null));
        frame.PreviewTitle = "Icon";

        byte[] saved = ObjectDecks.Save(presentation);

        XElement slide = ObjectDecks.Xml(saved, ObjectDecks.Slide1);
        Assert.IsEmpty(slide.Descendants(s_mc + "AlternateContent"), "The Office 2010 form needs no alternate content.");
        XElement data = slide.Descendants(s_a + "graphicData").Single();
        Assert.AreEqual("http://schemas.openxmlformats.org/presentationml/2006/ole", data.Attribute("uri")!.Value);
        XElement element = data.Elements().Single();
        Assert.AreEqual(s_p + "oleObj", element.Name);
        Assert.AreEqual("Package|Packager|1|500|600", string.Join('|', s_attributes.Select(name => element.Attribute(name)!.Value)));
        Assert.IsNull(element.Attribute("spid"));
        CollectionAssert.AreEqual(s_children, element.Elements().Select(static child => child.Name.LocalName).ToArray());
        Assert.AreEqual("full", element.Element(s_p + "embed")!.Attribute("followColorScheme")!.Value);
        XElement picture = element.Element(s_p + "pic")!;
        Assert.AreEqual("Icon", picture.Descendants(s_p + "cNvPr").Single().Attribute("title")!.Value);
        Assert.AreEqual("1000 2000 3000 4000", string.Join(' ', picture.Descendants(s_a + "xfrm").Single().Descendants().Attributes().Select(static attribute => attribute.Value)));
        Assert.AreEqual((OleType, "../embeddings/oleObject1.bin", null), Relationship(saved, element));
        CollectionAssert.AreEqual(s_compound, ObjectDecks.Part(saved, "ppt/embeddings/oleObject1.bin"));

        OleObjectFrame again = Frames(ObjectDecks.Load(saved)).Single();
        Assert.AreEqual(("Package", "Packager", true, "Icon"), (again.ProgId, again.ObjectName, again.DisplayAsIcon, again.PreviewTitle));
        Assert.AreEqual(frame.ImageSize, again.ImageSize);
        Assert.IsNotNull(again.Preview?.Blip.Image);
        OleEmbeddedData read = ((EmbeddedOle)again.Source).Data;
        Assert.AreEqual((OleDataKind.CompoundFile, BlobId.Compute(s_compound)), (read.Kind, read.Data));
    }

    [TestMethod]
    [DataRow("Excel.Sheet.12", "Microsoft_Excel_Worksheet1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [DataRow("Excel.SheetMacroEnabled.12", "Microsoft_Excel_Worksheet1.xlsm", "application/vnd.ms-excel.sheet.macroEnabled.12")]
    [DataRow("Word.Document.12", "Microsoft_Word_Document1.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [DataRow("Word.DocumentMacroEnabled.12", "Microsoft_Word_Document1.docm", "application/vnd.ms-word.document.macroEnabled.12")]
    [DataRow("PowerPoint.Show.12", "Microsoft_PowerPoint_Presentation1.pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation")]
    [DataRow("PowerPoint.ShowMacroEnabled.12", "Microsoft_PowerPoint_Presentation1.pptm", "application/vnd.ms-powerpoint.presentation.macroEnabled.12")]
    [DataRow("Other.1", "package1.bin", "application/vnd.openxmlformats-officedocument.package")]
    public void Package_GetsTheNameAndTypeOfItsDocument(string progId, string part, string contentType)
    {
        using var presentation = Presentation.Create();
        Add(presentation, s_package, OleDataKind.OoxmlPackage).ProgId = progId;

        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual((PackageType, "../embeddings/" + part, null), Relationship(saved, Objects(saved).Single()));
        CollectionAssert.AreEqual(s_package, ObjectDecks.Part(saved, "ppt/embeddings/" + part));
        Assert.Contains(contentType, ObjectDecks.Text(saved, "[Content_Types].xml"));
        Assert.AreEqual(OleDataKind.OoxmlPackage, ((EmbeddedOle)Frames(ObjectDecks.Load(saved)).Single().Source).Data.Kind);
    }

    [TestMethod]
    public void EveryObject_HasItsOwnPart_AndTheOutputIsTheSameEachTime()
    {
        using var presentation = Presentation.Create();
        OleObjectFrame first = Add(presentation, s_compound, OleDataKind.CompoundFile);
        Add(presentation, s_package, OleDataKind.OoxmlPackage).ProgId = "Excel.Sheet.12";
        _ = presentation.Slides[0].Shapes.Shapes.InsertClone(0, first);

        byte[] saved = ObjectDecks.Save(presentation);

        CollectionAssert.AreEqual(s_numbered, ObjectDecks.PartNames(saved).Where(static name => name.StartsWith("ppt/embeddings/", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(ObjectDecks.Part(saved, ObjectDecks.Slide1), ObjectDecks.Part(ObjectDecks.Save(presentation), ObjectDecks.Slide1));
    }

    [TestMethod]
    public void ObjectWithoutAPreview_StillHasThePictureThatTheSchemaRequires()
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, s_compound, OleDataKind.CompoundFile);

        XElement picture = Objects(ObjectDecks.Save(presentation)).Single().Element(s_p + "pic")!;

        Assert.IsNull(picture.Descendants(s_a + "blip").Single().Attribute(s_r + "embed"));
        Assert.AreEqual("3000", picture.Descendants(s_a + "ext").Single().Attribute("cx")!.Value);
    }

    [TestMethod]
    public void NewSourceOfAReadObject_IsWrittenInBothForms_AndTheOldPartGoes()
    {
        Presentation presentation = ObjectDecks.Load(OleObjectReaderTests.Deck());
        OleObjectFrame frame = Frames(presentation).Single();
        frame.SetSource(new EmbeddedOle(new OleEmbeddedData(presentation.Blobs.Add(s_package), OleDataKind.OoxmlPackage)));

        byte[] saved = ObjectDecks.Save(presentation);

        XElement[] objects = [.. Objects(saved)];
        Assert.HasCount(2, objects, "The VML choice that was read stays.");
        foreach (XElement element in objects)
        {
            Assert.AreEqual((PackageType, "../embeddings/Microsoft_Excel_Worksheet1.xlsx", null), Relationship(saved, element));
            Assert.AreEqual("full", element.Element(s_p + "embed")!.Attribute("followColorScheme")!.Value);
        }

        Assert.DoesNotContain("ppt/embeddings/oleObject1.bin", ObjectDecks.PartNames(saved));
    }

    internal static OleObjectFrame Add(Presentation presentation, byte[] data, OleDataKind kind)
    {
        return Add(presentation, new EmbeddedOle(new OleEmbeddedData(presentation.Blobs.Add(data), kind)));
    }

    internal static OleObjectFrame Add(Presentation presentation, OleObjectSource source)
    {
        Slide slide = presentation.Slides.Count == 0 ? presentation.Slides.Add(presentation.Layouts[^1]) : presentation.Slides[0];
        var frame = new OleObjectFrame(source) { Transform = new DeclaredTransform(new Point2D(new Length(1000), new Length(2000)), new Size2D(new Length(3000), new Length(4000)), null, null, null) };
        slide.Shapes.Shapes.AttachLast(frame);
        return frame;
    }

    internal static OleObjectFrame[] Frames(Presentation presentation)
    {
        return [.. presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>()];
    }

    internal static IEnumerable<XElement> Objects(byte[] package)
    {
        return ObjectDecks.Xml(package, ObjectDecks.Slide1).Descendants(s_p + "oleObj");
    }

    internal static (string Type, string Target, string? Mode) Relationship(byte[] package, XElement element)
    {
        XElement relationship = ObjectDecks.Xml(package, ObjectDecks.Slide1Relationships).Elements().Single(item => item.Attribute("Id")!.Value == element.Attribute(s_r + "id")!.Value);
        return (relationship.Attribute("Type")!.Value, relationship.Attribute("Target")!.Value, relationship.Attribute("TargetMode")?.Value);
    }
}