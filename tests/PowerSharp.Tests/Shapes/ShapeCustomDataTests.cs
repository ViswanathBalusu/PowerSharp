// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// The tags of a shape (<c>p:nvPr/p:custDataLst</c>) through a load, an edit of the shape and a save (T09.29.01). Shapes have no
/// <c>CustomData</c> property yet; this covers what is kept without it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-010")]
public sealed class ShapeCustomDataTests
{
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    public void Save_ShapeWithTagsMoved_KeepsTheListAndTheTagsPart()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"7\" name=\"Tagged\"/><p:cNvSpPr/><p:nvPr><p:custDataLst><p:tags r:id=\"rId84\"/></p:custDataLst></p:nvPr></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></p:spPr></p:sp>";
        var changed = new OpcPart(slide.PartName, slide.ContentType, slide.Xml!.Replace("</p:spTree>", Shape + "</p:spTree>", StringComparison.Ordinal));
        foreach (OpcRelationship relationship in slide.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        _ = changed.AddRelationship(Relationships + "tags", "../tags/tag1.xml", id: "rId84");
        builder.Parts[builder.Parts.IndexOf(slide)] = changed;
        _ = builder.AddPart("/ppt/tags/tag1.xml", "application/vnd.openxmlformats-officedocument.presentationml.tags+xml", $"<p:tagLst xmlns:p=\"{P}\"><p:tag name=\"KEY\" val=\"1\"/></p:tagLst>");
        using var presentation = Presentation.Load(new MemoryStream(builder.Build(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        Shape tagged = presentation.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Tagged");
        tagged.Transform = new DeclaredTransform(new Point2D(new Length(10), new Length(20)), null, null, null, null);

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        using var zip = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        XDocument saved = Read(zip, MinimalPptx.SlidePartName.TrimStart('/'));
        XElement list = saved.Descendants(XName.Get("sp", P)).Single(static sp => sp.Descendants(XName.Get("cNvPr", P)).Single().Attribute("name")!.Value == "Tagged").Descendants(XName.Get("custDataLst", P)).Single();
        string id = list.Element(XName.Get("tags", P))!.Attribute(XName.Get("id", Relationships.TrimEnd('/')))!.Value;
        XDocument links = Read(zip, "ppt/slides/_rels/" + Path.GetFileName(MinimalPptx.SlidePartName) + ".rels");
        Assert.AreEqual(Relationships + "tags", links.Root!.Elements().Single(element => element.Attribute("Id")!.Value == id).Attribute("Type")!.Value);
        Assert.AreEqual("KEY", Read(zip, "ppt/tags/tag1.xml").Root!.Elements().Single().Attribute("name")!.Value);
    }

    private static XDocument Read(ZipArchive zip, string name)
    {
        using Stream stream = zip.GetEntry(name)!.Open();
        return XDocument.Load(stream);
    }
}
