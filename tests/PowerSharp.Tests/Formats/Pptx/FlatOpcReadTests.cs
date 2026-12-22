// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of loading flat OPC presentations (T21.08.01, FR-PPTX-200, SR-PPTX-051). The flat documents are written here from the entries of a ZIP package with
/// <see cref="ZipArchive"/> and LINQ to XML, so that neither the flat writer nor the reader under test says what the document holds.
/// </summary>
[TestClass]
[Requirement("FR-PPTX-200")]
[Requirement("SR-PPTX-051")]
public sealed class FlatOpcReadTests
{
    private static readonly XNamespace s_pkg = "http://schemas.microsoft.com/office/2006/xmlPackage";
    private static readonly XNamespace s_types = "http://schemas.openxmlformats.org/package/2006/content-types";

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void Load_FlatOpcInAnyOrderAndEitherEncoding_BuildsTheSameModel(bool reversed, bool binaryXml)
    {
        byte[] zip = new RepairDeck().Build().Build();
        using Presentation expected = Load(zip);
        using Presentation presentation = Load(Flatten(zip, reversed, binaryXml));

        Assert.AreEqual(DocumentFormat.PptxFlatXml, presentation.SourceFormat);
        Assert.AreEqual(0, presentation.LoadReport.Repairs.Count);
        Assert.AreEqual("256 257", string.Join(' ', presentation.Slides.Select(static slide => slide.Id)));
        Assert.AreEqual("2147483649 2147483650", string.Join(' ', presentation.Masters[0].Layouts.Select(static layout => layout.Id)));
        Assert.AreSame(presentation.Masters[0].Layouts[1], presentation.Slides[1].Layout);
        Assert.IsNotNull(presentation.Slides[0].Notes);
        Assert.AreEqual("One", presentation.Masters[0].Theme.Name);
        Assert.AreEqual(expected.Slides[0].Shapes.Shapes.Count, presentation.Slides[0].Shapes.Shapes.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_FlatOpcBinaryPart_KeepsItsBytes()
    {
        byte[] content = [.. Enumerable.Range(0, 1000).Select(static i => (byte)(i * 7))];
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        _ = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName)
            .AddRelationship(RepairDeck.R + "/oleObject", "../embeddings/oleObject1.bin", id: "rId81");
        _ = builder.AddPart("/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", content);

        using Presentation presentation = Load(Flatten(builder.Build(), reversed: true, binaryXml: false));

        using Stream stored = presentation.SourcePackage!.Package.GetPart(PartName.Parse("/ppt/embeddings/oleObject1.bin"))!.OpenRead();
        using var copy = new MemoryStream();
        stored.CopyTo(copy);
        CollectionAssert.AreEqual(content, copy.ToArray());
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false));
    }

    private static byte[] Flatten(byte[] package, bool reversed, bool binaryXml)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        XElement types = XDocument.Parse(Encoding.UTF8.GetString(Read(zip.GetEntry("[Content_Types].xml")!))).Root!;
        List<ZipArchiveEntry> entries = [.. zip.Entries.Where(static entry => entry.FullName != "[Content_Types].xml")];
        if (reversed)
        {
            entries.Reverse();
        }

        var root = new XElement(s_pkg + "package", new XAttribute(XNamespace.Xmlns + "pkg", s_pkg.NamespaceName));
        foreach (ZipArchiveEntry entry in entries)
        {
            string name = "/" + entry.FullName;
            string contentType = types.Elements(s_types + "Override").FirstOrDefault(e => (string?)e.Attribute("PartName") == name)?.Attribute("ContentType")?.Value
                ?? types.Elements(s_types + "Default").First(e => name.EndsWith("." + (string?)e.Attribute("Extension"), StringComparison.OrdinalIgnoreCase)).Attribute("ContentType")!.Value;
            byte[] data = Read(entry);
            bool xml = contentType.EndsWith("xml", StringComparison.Ordinal);
            XElement holder = xml && !binaryXml
                ? new XElement(s_pkg + "xmlData", XDocument.Load(new MemoryStream(data), System.Xml.Linq.LoadOptions.PreserveWhitespace).Root)
                : new XElement(s_pkg + "binaryData", Convert.ToBase64String(data, Base64FormattingOptions.InsertLineBreaks));
            root.Add(new XElement(s_pkg + "part", new XAttribute(s_pkg + "name", name), new XAttribute(s_pkg + "contentType", contentType), holder));
        }

        string text = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><?mso-application progid=\"PowerPoint.Show\"?>" + root.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        return Encoding.UTF8.GetBytes(text);
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream content = entry.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }
}
