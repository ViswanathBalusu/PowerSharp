// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the flat OPC writer (T21.08.02, FR-PPTX-201, SR-PPTX-050). The expected document is derived from the ZIP form of the same presentation,
/// whose entries are written by another writer, with <see cref="ZipArchive"/>, LINQ to XML and <see cref="Convert"/>.
/// </summary>
[TestClass]
[Requirement("FR-PPTX-201")]
[Requirement("SR-PPTX-050")]
public sealed class FlatOpcWriterTests
{
    private const string Prolog = "<?xml version=\"1.0\" standalone=\"yes\"?>\n<?mso-application progid=\"PowerPoint.Show\"?>\n<pkg:package xmlns:pkg=\"http://schemas.microsoft.com/office/2006/xmlPackage\">\n  <pkg:part pkg:name=\"/_rels/.rels\" pkg:contentType=\"application/vnd.openxmlformats-package.relationships+xml\">\n    <pkg:xmlData><Relationships";

    private static readonly XNamespace s_pkg = "http://schemas.microsoft.com/office/2006/xmlPackage";
    private static readonly XNamespace s_types = "http://schemas.openxmlformats.org/package/2006/content-types";

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_FlatXml_HoldsThePartsOfThePackageInItsOrder()
    {
        byte[] content = [.. Enumerable.Range(0, 1000).Select(static i => (byte)(i * 7))];
        using Presentation presentation = Load(content);
        byte[] zip = Save(presentation, DocumentFormat.Pptx);
        byte[] flat = Save(presentation, DocumentFormat.PptxFlatXml);

        StringAssert.StartsWith(Encoding.UTF8.GetString(flat), Prolog);
        using var archive = new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
        XElement types = XDocument.Parse(Encoding.UTF8.GetString(Read(archive.GetEntry("[Content_Types].xml")!))).Root!;
        ZipArchiveEntry[] entries = [.. archive.Entries.Where(static entry => entry.FullName != "[Content_Types].xml")];
        XElement[] parts = [.. XDocument.Load(new MemoryStream(flat), System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!.Elements(s_pkg + "part")];

        CollectionAssert.AreEqual(
            entries.Select(static entry => "/" + entry.FullName).ToArray(),
            parts.Select(static part => (string)part.Attribute(s_pkg + "name")!).ToArray());
        int binary = 0;
        foreach ((ZipArchiveEntry entry, XElement part) in entries.Zip(parts))
        {
            string name = "/" + entry.FullName;
            string contentType = types.Elements(s_types + "Override").FirstOrDefault(e => (string?)e.Attribute("PartName") == name)?.Attribute("ContentType")?.Value
                ?? types.Elements(s_types + "Default").First(e => name.EndsWith("." + (string?)e.Attribute("Extension"), StringComparison.OrdinalIgnoreCase)).Attribute("ContentType")!.Value;
            Assert.AreEqual(contentType, (string?)part.Attribute(s_pkg + "contentType"), name);
            Assert.IsNull(part.Attribute(s_pkg + "compression"), name);
            XElement holder = part.Elements().Single();
            if (contentType.EndsWith("xml", StringComparison.Ordinal))
            {
                Assert.AreEqual(s_pkg + "xmlData", holder.Name, name);
                XElement expected = XDocument.Load(new MemoryStream(Read(entry)), System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!;
                Assert.IsTrue(XNode.DeepEquals(Normalize(expected), Normalize(holder.Elements().Single())), name);
            }
            else
            {
                binary++;
                Assert.AreEqual(s_pkg + "binaryData", holder.Name, name);
                string expected = string.Join('\n', Convert.ToBase64String(Read(entry)).Chunk(76).Select(static line => new string(line)));
                Assert.AreEqual(expected, holder.Value, name);
            }
        }

        Assert.AreEqual(1, binary);
        using var again = Presentation.Load(new MemoryStream(flat, writable: false));
        Assert.AreEqual(presentation.Slides.Count, again.Slides.Count);
    }

    [TestMethod]
    [DoNotParallelize] // It encodes a large part; the tests of other classes would take its processor time.
    [TestCategory(TestCategories.Unit)]
    public void Save_FlatXmlWithALargeBinaryPart_DoesNotHoldItInMemory()
    {
        byte[] content = new byte[24 * 1024 * 1024];
        new Random(1).NextBytes(content);
        using Presentation presentation = Load(content);
        using var warmUp = new MemoryStream();
        presentation.Save(warmUp, DocumentFormat.PptxFlatXml);
        long length = warmUp.Length;
        warmUp.SetLength(0);

        long before = GC.GetAllocatedBytesForCurrentThread();
        presentation.Save(Stream.Null, DocumentFormat.PptxFlatXml);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsGreaterThan(content.Length * 4L / 3, length);
        Assert.IsLessThan(content.Length / 2, allocated);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_FlatXmlOfAPasswordProtectedPresentation_WritesNothing()
    {
        using Presentation presentation = Load([1, 2, 3]);
        using var password = SecretValue.FromChars("secret");
        presentation.Security.SetPassword(password);
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, DocumentFormat.PptxFlatXml));

        Assert.AreEqual(0, output.Length);
    }

    private static Presentation Load(byte[] binary)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        _ = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName)
            .AddRelationship(RepairDeck.R + "/oleObject", "../embeddings/oleObject1.bin", id: "rId81");
        _ = builder.AddPart("/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", binary);
        return Presentation.Load(new MemoryStream(builder.Build(), writable: false));
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    // Namespace declarations are placed differently in a part and inside the flat document; the names they give are compared with the elements.
    private static XElement Normalize(XElement element)
    {
        return new XElement(
            element.Name,
            element.Attributes().Where(static a => !a.IsNamespaceDeclaration).OrderBy(static a => a.Name.ToString(), StringComparer.Ordinal),
            element.Nodes().Select(static node => node is XElement child ? Normalize(child) : node));
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
