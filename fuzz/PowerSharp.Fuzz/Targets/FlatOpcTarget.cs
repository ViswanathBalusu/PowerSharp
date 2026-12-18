// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The flat OPC reader (T06.13.05, TR-PKG-016, spec 06 sections 4.16 and 6.14): <see cref="FlatOpcReader.Read(Stream, PackageReadOptions, OperationScope)"/>
/// turns a <c>pkg:package</c> document into the package model, and the target then visits what the reader built: every part with its
/// name, content type, content and relationships, the package relationships and the content type overrides. The XML mutator mutates
/// the seeds (the elements and attributes of <c>pkg:part</c>, the base64 of <c>pkg:binaryData</c>, the part names, the relationships).
/// </summary>
/// <remarks>
/// A document that is not a flat OPC package, is not well-formed or exceeds a limit ends the run in the exception of the reader's error
/// model, which the oracle accepts. A package that is read must be consistent: format flat OPC, one part for each name, a content type for
/// each part, a content that has the length that the part declares, and an enumerable relationship collection.
/// </remarks>
internal sealed class FlatOpcTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "flat-opc";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<pkg:package", "</pkg:package>", "<pkg:part", "</pkg:part>", "<pkg:xmlData>", "</pkg:xmlData>", "<pkg:binaryData>", "</pkg:binaryData>",
        "xmlns:pkg=\"" + FlatOpcSeeds.PackageNamespace + "\"", "pkg:name=\"", "pkg:contentType=\"", "pkg:compression=\"", "pkg:padding=\"",
        "pkg:compression=\"store\"", "pkg:compression=\"normal\"", "<?mso-application progid=\"PowerPoint.Show\"?>",
        "/_rels/.rels", "/ppt/_rels/presentation.xml.rels", "/ppt/presentation.xml", "/ppt/slides/slide1.xml", "/ppt/media/image1.png",
        "/docProps/core.xml", "/[Content_Types].xml", "/a/../b", "/a//b", "/a/", "/a.rels", "%2F", "%41", "\\", "..",
        "application/vnd.openxmlformats-package.relationships+xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml",
        "application/xml", "image/png", "<Relationships", "<Relationship Id=\"rId1\"", " Type=\"", " Target=\"", " TargetMode=\"External\"",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "AAAA", "====", "!", "\r\n",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        using OpcPackage package = FlatOpcReader.Read(stream, PackageReadOptions.Default, scope);
        return Inspect(package);
    }

    private static FuzzRunResult Inspect(OpcPackage package)
    {
        if (package.Format != PackageFormat.FlatOpc)
        {
            throw new InvalidOperationException("A package that FlatOpcReader read does not have the format FlatOpc.");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[8192];
        HashSet<string> names = new(StringComparer.Ordinal);
        int elements = 0;
        foreach (OpcPart part in package.Parts)
        {
            elements++;
            string name = part.Name.Value;
            if (!names.Add(name))
            {
                throw new InvalidOperationException("A flat OPC package has two parts with the same name.");
            }

            if (string.IsNullOrEmpty(part.ContentType))
            {
                throw new InvalidOperationException("A part of a flat OPC package has no content type.");
            }

            Append(hash, name);
            Append(hash, part.ContentType);
            Append(hash, ReadContent(part, hash, buffer).ToString(System.Globalization.CultureInfo.InvariantCulture));
            elements += Describe(part.Relationships, hash);
        }

        elements += Describe(package.Relationships, hash);
        foreach (KeyValuePair<PartName, string> entry in package.ContentTypes.Overrides)
        {
            Append(hash, entry.Key.Value);
            Append(hash, entry.Value);
        }

        return new FuzzRunResult(elements, TextInput.Ok, Convert.ToHexString(hash.GetHashAndReset()));
    }

    // The content of a part, to its end: the number of bytes, which must be the length that the part declares.
    private static long ReadContent(OpcPart part, IncrementalHash hash, byte[] buffer)
    {
        long total = 0;
        using Stream content = part.OpenRead();
        int read;
        while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            hash.AppendData(buffer, 0, read);
        }

        if (part.Length is { } declared && declared != total)
        {
            throw new InvalidOperationException("A part of a flat OPC package yielded another number of bytes than its Length.");
        }

        return total;
    }

    private static int Describe(RelationshipCollection relationships, IncrementalHash hash)
    {
        int count = 0;
        foreach (Relationship relationship in relationships)
        {
            count++;
            Append(hash, relationship.Id);
            Append(hash, relationship.Type);
            Append(hash, relationship.Target);
            Append(hash, relationship.TargetMode.ToString());
            Append(hash, relationship.ResolvedTarget?.Value ?? string.Empty);
        }

        if (count != relationships.Count)
        {
            throw new InvalidOperationException("A relationship collection enumerates another number of relationships than its Count.");
        }

        return count;
    }

    private static void Append(IncrementalHash hash, string text)
    {
        byte[] bytes = Encoding.Unicode.GetBytes(text);
        hash.AppendData(BitConverter.GetBytes(bytes.Length));
        hash.AppendData(bytes);
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        return
        [
            Encoding.UTF8.GetBytes(FlatOpcSeeds.Deck()),
            Encoding.UTF8.GetBytes(FlatOpcSeeds.Minimal()),
            Encoding.UTF8.GetBytes(FlatOpcSeeds.Empty()),
            Encoding.UTF8.GetBytes(FlatOpcSeeds.NameProblems()),
            Encoding.UTF8.GetBytes(FlatOpcSeeds.NamespacesInScope()),
            Encoding.UTF8.GetBytes(FlatOpcSeeds.BadBinaryData()),
            Encoding.UTF8.GetBytes(FlatOpcSeeds.NotFlatOpc()),
            Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(FlatOpcSeeds.Minimal())).ToArray(),
        ];
    }
}

/// <summary>The flat OPC documents that the flat OPC target and the format detector start from, written the way Office saves them.</summary>
internal static class FlatOpcSeeds
{
    public const string PackageNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";

    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string OfficeDocumentRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string Declaration = "<?xml version=\"1.0\" standalone=\"yes\"?>\n<?mso-application progid=\"PowerPoint.Show\"?>\n";

    // The 8-byte PNG signature and an IHDR chunk.
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    /// <summary>
    /// A presentation: the package relationships, a presentation with one slide, a slide with an image and a hyperlink, the image as
    /// base64, and the core properties. It has four parts (the presentation, the slide, the image and the core properties; relationships
    /// parts are not parts) and five relationships (two of the package, one of the presentation, two of the slide; the hyperlink is
    /// external).
    /// </summary>
    /// <returns>The document.</returns>
    public static string Deck()
    {
        return Declaration
            + Package(
                RelationshipsPart("/_rels/.rels", [("rId1", OfficeDocumentRelationship, "ppt/presentation.xml", false), ("rId2", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml", false)], padding: 512)
                + XmlPart("/ppt/presentation.xml", PresentationContentType, "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>")
                + RelationshipsPart("/ppt/_rels/presentation.xml.rels", [("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", "slides/slide1.xml", false)])
                + XmlPart("/ppt/slides/slide1.xml", SlideContentType, "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>")
                + RelationshipsPart("/ppt/slides/_rels/slide1.xml.rels", [("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../media/image1.png", false), ("rId2", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.com/", true)])
                + "<pkg:part pkg:name=\"/ppt/media/image1.png\" pkg:contentType=\"image/png\" pkg:compression=\"store\"><pkg:binaryData>" + Convert.ToBase64String(s_png) + "</pkg:binaryData></pkg:part>"
                + XmlPart("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml", "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>"));
    }

    /// <summary>A package with one part.</summary>
    /// <returns>The document.</returns>
    public static string Minimal()
    {
        return "<?xml version=\"1.0\"?>\n" + Package(XmlPart("/a.xml", "application/xml", "<a/>"));
    }

    /// <summary>A package without parts.</summary>
    /// <returns>The document.</returns>
    public static string Empty()
    {
        return "<pkg:package xmlns:pkg=\"" + PackageNamespace + "\"/>";
    }

    /// <summary>Parts with names that are not part names, a repeated name, a name that is the folder of another part, and a part without content type.</summary>
    /// <returns>The document.</returns>
    public static string NameProblems()
    {
        return Package(
            XmlPart("/a.xml", "application/xml", "<a/>")
            + XmlPart("/a.xml", "application/xml", "<b/>")
            + XmlPart("relative.xml", "application/xml", "<c/>")
            + XmlPart("/x//y.xml", "application/xml", "<d/>")
            + XmlPart("/folder", "application/xml", "<e/>")
            + XmlPart("/folder/file.xml", "application/xml", "<f/>")
            + "<pkg:part pkg:name=\"/nocontenttype.xml\"><pkg:xmlData><g/></pkg:xmlData></pkg:part>"
            + RelationshipsPart("/missing/_rels/part.xml.rels", [("rId1", "http://example.com/t", "x.xml", false)]));
    }

    /// <summary>Content with namespace declarations on the part, on the <c>pkg:xmlData</c> element and in the content, and an <c>mc:Ignorable</c> attribute.</summary>
    /// <returns>The document.</returns>
    public static string NamespacesInScope()
    {
        return "<pkg:package xmlns:pkg=\"" + PackageNamespace + "\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">"
            + "<pkg:part pkg:name=\"/ppt/slides/slide1.xml\" pkg:contentType=\"" + SlideContentType + "\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\">"
            + "<pkg:xmlData xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:x=\"urn:x\"><p:sld mc:Ignorable=\"x\" x:v=\"1\"><a:t>text</a:t></p:sld></pkg:xmlData></pkg:part>"
            + "<pkg:part pkg:name=\"/empty.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData/></pkg:part>"
            + "<pkg:part pkg:name=\"/none.bin\" pkg:contentType=\"application/octet-stream\"/>"
            + "</pkg:package>";
    }

    /// <summary>Binary parts: base64 with white space, base64 with a bad character, and base64 with bad padding.</summary>
    /// <returns>The document.</returns>
    public static string BadBinaryData()
    {
        string valid = Convert.ToBase64String(s_png);
        return Package(
            "<pkg:part pkg:name=\"/ok.png\" pkg:contentType=\"image/png\"><pkg:binaryData>" + valid[..16] + "\n   " + valid[16..] + "</pkg:binaryData></pkg:part>"
            + "<pkg:part pkg:name=\"/bad.png\" pkg:contentType=\"image/png\"><pkg:binaryData>!!!!AAAA</pkg:binaryData></pkg:part>"
            + "<pkg:part pkg:name=\"/pad.png\" pkg:contentType=\"image/png\"><pkg:binaryData>AAAAA===</pkg:binaryData></pkg:part>"
            + "<pkg:part pkg:name=\"/empty.png\" pkg:contentType=\"image/png\"><pkg:binaryData/></pkg:part>");
    }

    /// <summary>An XML document with another root element in the same namespace.</summary>
    /// <returns>The document.</returns>
    public static string NotFlatOpc()
    {
        return "<pkg:other xmlns:pkg=\"" + PackageNamespace + "\"><pkg:part pkg:name=\"/a.xml\" pkg:contentType=\"application/xml\"><pkg:xmlData><a/></pkg:xmlData></pkg:part></pkg:other>";
    }

    private static string Package(string parts)
    {
        return "<pkg:package xmlns:pkg=\"" + PackageNamespace + "\">" + parts + "</pkg:package>";
    }

    private static string XmlPart(string name, string contentType, string content)
    {
        return "<pkg:part pkg:name=\"" + name + "\" pkg:contentType=\"" + contentType + "\"><pkg:xmlData>" + content + "</pkg:xmlData></pkg:part>";
    }

    private static string RelationshipsPart(string name, (string Id, string Type, string Target, bool External)[] relationships, int? padding = null)
    {
        var content = new StringBuilder("<Relationships xmlns=\"" + RelationshipsNamespace + "\">");
        foreach ((string id, string type, string target, bool external) in relationships)
        {
            _ = content.Append("<Relationship Id=\"").Append(id).Append("\" Type=\"").Append(type).Append("\" Target=\"").Append(target).Append('"')
                .Append(external ? " TargetMode=\"External\"" : string.Empty).Append("/>");
        }

        _ = content.Append("</Relationships>");
        string attribute = padding is { } value ? " pkg:padding=\"" + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"" : string.Empty;
        return "<pkg:part pkg:name=\"" + name + "\" pkg:contentType=\"" + RelationshipsContentType + "\"" + attribute + "><pkg:xmlData>" + content + "</pkg:xmlData></pkg:part>";
    }
}
