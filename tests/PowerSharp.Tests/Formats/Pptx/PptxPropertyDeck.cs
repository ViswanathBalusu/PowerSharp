// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// A hand-written PPTX for the inspector and the property updater: two slides (one with notes, comments and an external hyperlink), a custom
/// XML part, an embedded object and optional macros, signature and property parts. It is built with <see cref="ZipArchive"/>, and the entries
/// are read back with a reader of the central directory of its own, so that nothing under test computes the expected values.
/// </summary>
internal static class PptxPropertyDeck
{
    public const string SlideMarker = "SLIDE-BODY-MARKER-";

    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Office = "application/vnd.openxmlformats-officedocument.";

    public static byte[] Build(bool macros = false, bool signed = false, bool coreAndApp = true)
    {
        var overrides = new List<(string Part, string Type)>
        {
            ("/ppt/presentation.xml", macros ? "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml" : Office + "presentationml.presentation.main+xml"),
            ("/ppt/slides/slide1.xml", Office + "presentationml.slide+xml"),
            ("/ppt/slides/slide2.xml", Office + "presentationml.slide+xml"),
            ("/ppt/notesSlides/notesSlide1.xml", Office + "presentationml.notesSlide+xml"),
            ("/ppt/comments/comment1.xml", Office + "presentationml.comments+xml"),
            ("/ppt/embeddings/oleObject1.bin", Office + "oleObject"),
            ("/customXml/item1.xml", "application/xml"),
        };
        var packageRelationships = new List<(string Type, string Target)> { (R + "/officeDocument", "ppt/presentation.xml") };
        var items = new List<(string Name, string Text, bool Store)>();
        if (coreAndApp)
        {
            overrides.Add(("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml"));
            overrides.Add(("/docProps/app.xml", Office + "extended-properties+xml"));
            packageRelationships.Add(("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml"));
            packageRelationships.Add((R + "/extended-properties", "docProps/app.xml"));
        }

        var presentation = new List<(string Id, string Type, string Target, bool External)>
        {
            ("rId1", R + "/slide", "slides/slide1.xml", false),
            ("rId2", R + "/slide", "slides/slide2.xml", false),
            ("rId3", R + "/customXml", "../customXml/item1.xml", false),
        };
        if (macros)
        {
            overrides.Add(("/ppt/vbaProject.bin", "application/vnd.ms-office.vbaProject"));
            presentation.Add(("rId4", "http://schemas.microsoft.com/office/2006/relationships/vbaProject", "vbaProject.bin", false));
        }

        if (signed)
        {
            overrides.Add(("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin"));
            overrides.Add(("/_xmlsignatures/sig1.xml", "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml"));
            packageRelationships.Add(("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin", "_xmlsignatures/origin.sigs"));
        }

        StringBuilder types = new StringBuilder("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">")
            .Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>")
            .Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
        foreach ((string part, string type) in overrides)
        {
            _ = types.Append("<Override PartName=\"").Append(part).Append("\" ContentType=\"").Append(type).Append("\"/>");
        }

        items.Add(("[Content_Types].xml", types.Append("</Types>").ToString(), false));
        items.Add(("_rels/.rels", Relationships([.. packageRelationships.Select((relationship, i) => ($"rId{i + 1}", relationship.Type, relationship.Target, false))]), false));
        if (coreAndApp)
        {
            items.Add(("docProps/core.xml", "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>Old title</dc:title></cp:coreProperties>", false));
            items.Add(("docProps/app.xml", "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Company>Contoso</Company></Properties>", false));
        }

        items.Add(("ppt/presentation.xml", $"<p:presentation xmlns:p=\"{P}\" xmlns:r=\"{R}\"><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\"/><p:sldId id=\"257\" r:id=\"rId2\"/></p:sldIdLst><p:sldSz cx=\"9144000\" cy=\"6858000\" type=\"screen4x3\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>", false));
        items.Add(("ppt/_rels/presentation.xml.rels", Relationships([.. presentation]), false));

        // Padding keeps the slides out of the first and the last 64 KiB, which format detection and the directory search read.
        items.Add(("ppt/media/padding.xml", new string('p', 200_000), true));

        // The slides are stored, not compressed, and are not XML: parsing one fails, and reading one can be seen.
        items.Add(("ppt/slides/slide1.xml", SlideMarker + "1" + new string('x', 20000), true));
        items.Add(("ppt/slides/slide2.xml", SlideMarker + "2" + new string('y', 20000), true));
        items.Add(("ppt/slides/_rels/slide2.xml.rels", Relationships(
            ("rId1", R + "/notesSlide", "../notesSlides/notesSlide1.xml", false),
            ("rId2", R + "/comments", "../comments/comment1.xml", false),
            ("rId3", R + "/hyperlink", "https://example.org/", true),
            ("rId4", R + "/oleObject", "../embeddings/oleObject1.bin", false)), false));
        items.Add(("ppt/notesSlides/notesSlide1.xml", $"<p:notes xmlns:p=\"{P}\"/>", false));
        items.Add(("ppt/comments/comment1.xml", $"<p:cmLst xmlns:p=\"{P}\"><p:cm authorId=\"0\" idx=\"1\"><p:text>a</p:text></p:cm><p:cm authorId=\"0\" idx=\"2\"><p:text>b</p:text></p:cm><p:cm authorId=\"0\" idx=\"3\"/></p:cmLst>", false));
        items.Add(("ppt/embeddings/oleObject1.bin", "object", false));
        items.Add(("customXml/item1.xml", "<data/>", false));
        items.Add(("ppt/media/trailing.xml", new string('q', 200_000), true));
        if (macros)
        {
            items.Add(("ppt/vbaProject.bin", "vba", false));
        }

        if (signed)
        {
            items.Add(("_xmlsignatures/origin.sigs", string.Empty, false));
            items.Add(("_xmlsignatures/_rels/origin.sigs.rels", Relationships(("rId1", "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature", "sig1.xml", false)), false));
            items.Add(("_xmlsignatures/sig1.xml", "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>", false));
        }

        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text, bool store) in items)
            {
                using Stream entry = zip.CreateEntry(name, store ? CompressionLevel.NoCompression : CompressionLevel.SmallestSize).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return stream.ToArray();
    }

    /// <summary>Reads the central directory: per name, the method, the CRC-32 and the compressed bytes, in directory order.</summary>
    public static List<(string Name, ushort Method, uint Crc, byte[] Compressed)> Entries(byte[] zip)
    {
        ReadOnlySpan<byte> data = zip;
        int end = data.LastIndexOf("PK\x05\x06"u8);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data[(end + 10)..]);
        int at = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[(end + 16)..]);
        var result = new List<(string, ushort, uint, byte[])>(count);
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> header = data[at..];
            ushort method = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
            uint crc = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
            int name = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            int extra = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            int comment = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            int local = (int)BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
            string itemName = Encoding.UTF8.GetString(header.Slice(46, name));
            int start = local + 30 + BinaryPrimitives.ReadUInt16LittleEndian(data[(local + 26)..]) + BinaryPrimitives.ReadUInt16LittleEndian(data[(local + 28)..]);
            result.Add((itemName, method, crc, data.Slice(start, size).ToArray()));
            at += 46 + name + extra + comment;
        }

        return result;
    }

    private static string Relationships(params (string Id, string Type, string Target, bool External)[] relationships)
    {
        return "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + string.Concat(relationships.Select(r => $"<Relationship Id=\"{r.Id}\" Type=\"{r.Type}\" Target=\"{r.Target}\"{(r.External ? " TargetMode=\"External\"" : string.Empty)}/>"))
            + "</Relationships>";
    }
}
