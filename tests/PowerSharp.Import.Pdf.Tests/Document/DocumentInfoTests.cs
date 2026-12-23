// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Threading;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Document;

/// <summary>Tests of <see cref="DocumentInfo"/> and <see cref="XmpReader"/> (T31.06.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-107")]
[Requirement("FR-IMP-502")]
public sealed class DocumentInfoTests
{
    private const string Packet =
        """
        <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Keywords="k1, k2">
          <dc:title><rdf:Alt><rdf:li xml:lang="de">Titel</rdf:li><rdf:li xml:lang="x-default">Title &amp; more</rdf:li></rdf:Alt></dc:title>
          <dc:creator><rdf:Seq><rdf:li>Ann</rdf:li><rdf:li> </rdf:li><rdf:li>Bob</rdf:li></rdf:Seq></dc:creator>
          <dc:description><rdf:Alt><rdf:li xml:lang="en">About</rdf:li></rdf:Alt></dc:description>
          <pdf:Producer/>
        </rdf:Description>
        <rdf:Description rdf:about="" xmlns:xmp="http://ns.adobe.com/xap/1.0/">
          <xmp:CreateDate>2024-05-06T07:08:09+02:00</xmp:CreateDate>
          <xmp:ModifyDate>2024</xmp:ModifyDate>
          <xmp:Other><xmp:CreatorTool>nested</xmp:CreatorTool></xmp:Other>
        </rdf:Description>
        </rdf:RDF></x:xmpmeta>
        <?xpacket end="w"?>
        """;

    private const string Information =
        "/Title (Old) /Author (Old) /Creator (Writer) /Producer <FEFF00500030> /Subject ( ) /CreationDate (D:20200102) /ModDate (D:20200102030405Z)";

    private static PdfDocumentInfo Read(string information, byte[]? packet, int recovered = 0)
    {
        byte[] file = PdfTestDocument.File(
            ($"<< /Type /Catalog /Pages 2 0 R {(packet is null ? string.Empty : "/Metadata 4 0 R")} >>", null),
            ("<< /Type /Pages /Kids [] >>", null),
            ($"<< {information} >>", null),
            ("<< /Type /Metadata /Subtype /XML >>", packet ?? []));
        file = [.. file, .. " trailer << /Root 1 0 R /Info 3 0 R >>"u8];
        var context = new PdfOpenContext();
        using var document = new PdfDocument(context.Open(file));
        PdfDocumentInfo result = DocumentInfo.Read(document);
        Assert.AreEqual(recovered, context.Count("PS3104"));
        return result;
    }

    [TestMethod]
    public void TheDictionary_IsReadAlone()
    {
        PdfDocumentInfo info = Read(Information, null);

        Assert.AreEqual(
            new PdfDocumentInfo(
                "Old", "Old", null, null, "Writer", "P0", new DateTimeOffset(2020, 1, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero)),
            info);
        Assert.AreEqual(PdfDocumentInfo.Empty, Read(string.Empty, null));
    }

    [TestMethod]
    [DataRow("utf-8")]
    [DataRow("utf-16")]
    public void Xmp_WinsForWhatItHas(string encoding)
    {
        var text = Encoding.GetEncoding(encoding);
        PdfDocumentInfo info = Read(Information, [.. text.GetPreamble(), .. text.GetBytes(Packet)]);

        Assert.AreEqual(
            new PdfDocumentInfo(
                "Title & more", "Ann; Bob", "About", "k1, k2", "Writer", "P0",
                new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.FromHours(2)), new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            info);
    }

    [TestMethod]
    [DataRow("<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///c:/x\">]>")]
    [DataRow("<!DOCTYPE a [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]>")]
    public void ADocumentType_IsRejected(string declaration)
    {
        string packet = declaration + Packet.Replace("Titel", "&x;", StringComparison.Ordinal);
        Assert.AreEqual("Old", Read(Information, Encoding.UTF8.GetBytes(packet), recovered: 1).Title);
    }

    [TestMethod]
    public void DamagedMetadata_IsIgnored()
    {
        Assert.AreEqual("Old", Read(Information, "<x:xmpmeta"u8.ToArray(), recovered: 1).Title);
        Assert.AreEqual("Old", Read(Information, [], recovered: 1).Title);

        string deep = string.Concat(System.Linq.Enumerable.Repeat("<a>", 100_000));
        Assert.IsFalse(XmpReader.TryRead(Encoding.ASCII.GetBytes(deep), CancellationToken.None, out _));

        // White space and NUL around the packet, and a packet without any property.
        Assert.IsTrue(XmpReader.TryRead(Encoding.ASCII.GetBytes("\n <?xml version=\"1.0\"?><a/>\0\0"), CancellationToken.None, out PdfDocumentInfo info));
        Assert.AreEqual(PdfDocumentInfo.Empty, info);
    }

    [TestMethod]
    [DataRow("2024-02", "2024-02-01T00:00:00.0000000+00:00")]
    [DataRow("2024-02-03", "2024-02-03T00:00:00.0000000+00:00")]
    [DataRow("2024-02-03T04:05Z", "2024-02-03T04:05:00.0000000+00:00")]
    [DataRow(" 2024-02-03T04:05:06 ", "2024-02-03T04:05:06.0000000+00:00")]
    [DataRow("2024-02-03T04:05:06.25-05:30", "2024-02-03T04:05:06.2500000-05:30")]
    [DataRow("3.2.2024", null)]
    [DataRow("", null)]
    [DataRow(null, null)]
    public void Dates_AreRead(string? text, string? expected)
    {
        Assert.AreEqual(expected, XmpReader.ParseDate(text)?.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }
}
