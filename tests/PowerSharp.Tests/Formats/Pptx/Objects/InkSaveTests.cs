// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>Saving ink through a whole presentation: the part, its relationship and the block around it (SR-MED-070, SR-MED-073, SR-MED-074).</summary>
[TestClass]
[Requirement("SR-MED-074")]
public sealed class InkSaveTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string InkMl = "http://www.w3.org/2003/InkML";
    private const string CustomXml = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml";

    [TestMethod]
    public void NewInk_IsSavedWithItsPart_AndLoadsAgain()
    {
        byte[] saved = SaveNew(out _);

        XElement block = Read(saved, "ppt/slides/slide1.xml").Descendants(XName.Get("AlternateContent", Mc)).Single();
        XElement choice = block.Element(XName.Get("Choice", Mc))!;
        string id = choice.Elements().Single().Attributes().Single(static a => a.Name.LocalName == "id").Value;
        XElement relationship = Read(saved, "ppt/slides/_rels/slide1.xml.rels").Elements().Single(r => r.Attribute("Id")!.Value == id);
        Assert.AreEqual("p14", choice.Attribute("Requires")!.Value);
        Assert.IsFalse(block.Element(XName.Get("Fallback", Mc))!.HasElements);
        Assert.AreEqual(CustomXml, relationship.Attribute("Type")!.Value);
        Assert.AreEqual("../ink/ink1.xml", relationship.Attribute("Target")!.Value);
        Assert.HasCount(1, Read(saved, "ppt/ink/ink1.xml").Elements(XName.Get("trace", InkMl)));

        using Presentation again = Load(saved);
        InkShape ink = InkOf(again).Single();
        Assert.AreEqual(ColorSpec.FromHex("#FF0000"), ink.Traces[0].Brush.Color);
        Assert.AreEqual(new Length(360_000), ink.Traces[0].Points[1].X);
        CollectionAssert.AreEqual(saved, Save(again), "A second save changes nothing.");
    }

    [TestMethod]
    public void AnEditOfALoadedInk_IsWrittenIntoItsPart()
    {
        using Presentation presentation = Load(SaveNew(out _));
        InkShape ink = InkOf(presentation).Single();
        ink.SetBrush(ink.Traces[0], ink.Traces[0].Brush with { Color = ColorSpec.FromHex("#00FF00") });

        byte[] saved = Save(presentation);

        Assert.AreEqual(1, InkParts(saved));
        using Presentation again = Load(saved);
        Assert.AreEqual(ColorSpec.FromHex("#00FF00"), InkOf(again).Single().Traces[0].Brush.Color);
    }

    // The form of ECMA-376 is the relationship alone, and its schema allows no child (SR-SHP-007).
    [TestMethod]
    [Requirement("SR-SHP-007")]
    [DataRow(false)]
    [DataRow(true)]
    public void AContentPartWithoutProperties_GetsThemOnlyWithAValue(bool isNamed)
    {
        byte[] bare = ReplaceContentPart(SaveNew(out _));
        using Presentation presentation = Load(bare);
        InkShape ink = InkOf(presentation).Single();
        presentation.Slides[0].Name = "edited";
        if (isNamed)
        {
            ink.Name = "Signature";
        }

        XElement written = Read(Save(presentation), "ppt/slides/slide1.xml").Descendants().Single(static element => element.Name.LocalName == "contentPart");

        Assert.AreEqual(isNamed ? 1 : 0, written.Elements().Count(static element => element.Name.LocalName == "nvContentPartPr"));
        Assert.IsTrue(isNamed || !written.HasElements, written.ToString());
    }

    [TestMethod]
    [DataRow(false, false, 1)]
    [DataRow(true, false, 2)]
    [DataRow(false, true, 2)]
    public void AClone_SharesThePart_UntilEitherIsEdited(bool editOriginal, bool editClone, int parts)
    {
        using Presentation presentation = Load(SaveNew(out _));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        InkShape original = InkOf(presentation).Single();
        InkShape clone = shapes.InsertClone(shapes.Count, original);
        foreach (InkShape edited in new[] { editOriginal ? original : null, editClone ? clone : null }.OfType<InkShape>())
        {
            edited.SetBrush(edited.Traces[0], edited.Traces[0].Brush with { Color = ColorSpec.FromHex("#0000FF") });
        }

        byte[] saved = Save(presentation);

        Assert.AreEqual(parts, InkParts(saved));
        using Presentation again = Load(saved);
        InkShape[] ink = InkOf(again);
        Assert.AreEqual(ColorSpec.FromHex(editOriginal ? "#0000FF" : "#FF0000"), ink[0].Traces[0].Brush.Color);
        Assert.AreEqual(ColorSpec.FromHex(editClone ? "#0000FF" : "#FF0000"), ink[1].Traces[0].Brush.Color);
    }

    private static byte[] SaveNew(out InkShape ink)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(presentation.Layouts[0]);
        var brush = new InkBrush(null, ColorSpec.FromHex("#FF0000"), new Length(18_000), new Length(18_000), default, default, false, false, false, true, default, null);
        ink = slide.Shapes.Shapes.AddInk([new InkTrace(null, brush, [new(new Length(100_000), new Length(200_000), null, null), new(new Length(460_000), new Length(920_000), null, null)], null, null)]);
        return Save(presentation);
    }

    // The block around the content part becomes a content part with nothing but its relationship.
    private static byte[] ReplaceContentPart(byte[] package)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry("ppt/slides/slide1.xml")!;
            XElement slide;
            using (Stream input = entry.Open())
            {
                slide = XElement.Load(input);
            }

            XElement block = slide.Descendants(XName.Get("AlternateContent", Mc)).Single();
            XElement part = block.Descendants().Single(static element => element.Name.LocalName == "contentPart");
            block.ReplaceWith(new XElement(part.Name, part.Attributes().Where(static attribute => attribute.Name.LocalName == "id")));
            entry.Delete();
            using Stream output = archive.CreateEntry("ppt/slides/slide1.xml").Open();
            slide.Save(output);
        }

        return stream.ToArray();
    }

    private static InkShape[] InkOf(Presentation presentation)
    {
        return [.. presentation.Slides[0].Shapes.Descendants().OfType<InkShape>()];
    }

    private static int InkParts(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        return archive.Entries.Count(static entry => entry.FullName.StartsWith("ppt/ink/", StringComparison.Ordinal));
    }

    private static XElement Read(byte[] package, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        using Stream stream = archive.GetEntry(name)!.Open();
        return XElement.Load(stream);
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
