using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Fixture files and a temporary repository for the licensing and privacy tests (T36.02.06, T36.02.07). Files are built
/// byte by byte with <see cref="ZipBuilder"/> and <see cref="CfbBuilder"/>.
/// </summary>
internal static class CorpusFixtures
{
    public const string PkgRels = "http://schemas.openxmlformats.org/package/2006/relationships";
    public const string PkgTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    public const string PresentationNs = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string DrawingNs = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string OdfPresentation = "application/vnd.oasis.opendocument.presentation";
    public const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    public const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    public const string MetaNs = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    public const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    public const string DcNs = "http://purl.org/dc/elements/1.1/";
    public const string XlinkNs = "http://www.w3.org/1999/xlink";

    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string PptxMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

    public static byte[] Utf8(string text)
    {
        return new UTF8Encoding(false).GetBytes(text);
    }

    /// <summary>A minimal valid PPTX whose single slide holds <paramref name="slideXmlText"/> (already XML-escaped) and without any personal data; extra parts replace or add entries.</summary>
    public static byte[] Pptx(string slideXmlText, params (string Name, string Content)[] extra)
    {
        Dictionary<string, byte[]> parts = new(StringComparer.Ordinal)
        {
            ["[Content_Types].xml"] = Utf8($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{PkgTypes}"><Default Extension="rels" ContentType="{RelationshipsContentType}"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="jpeg" ContentType="image/jpeg"/><Override PartName="/ppt/presentation.xml" ContentType="{PptxMain}"/><Override PartName="/ppt/slides/slide1.xml" ContentType="{SlideType}"/></Types>"""),
            ["_rels/.rels"] = Utf8($"""<Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{RelNs}/officeDocument" Target="ppt/presentation.xml"/></Relationships>"""),
            ["ppt/presentation.xml"] = Utf8($"""<p:presentation xmlns:p="{PresentationNs}" xmlns:r="{RelNs}"><p:sldIdLst><p:sldId id="256" r:id="rId1"/></p:sldIdLst></p:presentation>"""),
            ["ppt/_rels/presentation.xml.rels"] = Utf8($"""<Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{RelNs}/slide" Target="slides/slide1.xml"/></Relationships>"""),
            ["ppt/slides/slide1.xml"] = Utf8($"""<p:sld xmlns:p="{PresentationNs}" xmlns:a="{DrawingNs}"><p:cSld><p:spTree><p:sp><p:txBody><a:bodyPr/><a:p><a:r><a:t>{slideXmlText}</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>"""),
        };
        foreach ((string name, string content) in extra)
        {
            parts[name] = Utf8(content);
        }

        ZipBuilder builder = new();
        foreach (KeyValuePair<string, byte[]> part in parts.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            builder.Add(part.Key, part.Value);
        }

        return builder.Build();
    }

    public static string Core(string? creator, string? lastModifiedBy, string? description = null)
    {
        string creatorXml = creator is null ? string.Empty : $"<dc:creator>{creator}</dc:creator>";
        string modifiedXml = lastModifiedBy is null ? string.Empty : $"<cp:lastModifiedBy>{lastModifiedBy}</cp:lastModifiedBy>";
        string descriptionXml = description is null ? string.Empty : $"<dc:description>{description}</dc:description>";
        return $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="{DcNs}" xmlns:dcterms="http://purl.org/dc/terms/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">{creatorXml}{descriptionXml}{modifiedXml}<dcterms:created xsi:type="dcterms:W3CDTF">2026-01-02T03:04:05Z</dcterms:created></cp:coreProperties>""";
    }

    public static string App(string application, string? company = null, string? manager = null)
    {
        string companyXml = company is null ? string.Empty : $"<Company>{company}</Company>";
        string managerXml = manager is null ? string.Empty : $"<Manager>{manager}</Manager>";
        return $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"><Application>{application}</Application><Slides>1</Slides>{managerXml}{companyXml}</Properties>""";
    }

    public static byte[] Odp(string metaXml, string contentBody, params (string Name, byte[] Data)[] extra)
    {
        ZipBuilder builder = new();
        builder.Add("mimetype", Utf8(OdfPresentation));
        builder.Add("META-INF/manifest.xml", Utf8($"""<manifest:manifest xmlns:manifest="{ManifestNs}" manifest:version="1.3"><manifest:file-entry manifest:full-path="/" manifest:media-type="{OdfPresentation}"/></manifest:manifest>"""));
        builder.Add("content.xml", Utf8($"""<office:document-content xmlns:office="{OfficeNs}" xmlns:text="{TextNs}" xmlns:dc="{DcNs}" xmlns:meta="{MetaNs}" xmlns:xlink="{XlinkNs}" office:version="1.3"><office:body>{contentBody}</office:body></office:document-content>"""));
        builder.Add("meta.xml", Utf8($"""<office:document-meta xmlns:office="{OfficeNs}" xmlns:meta="{MetaNs}" xmlns:dc="{DcNs}" office:version="1.3"><office:meta>{metaXml}</office:meta></office:document-meta>"""));
        foreach ((string name, byte[] data) in extra)
        {
            builder.Add(name, data);
        }

        return builder.Build();
    }

    public static byte[] FlatOdp(string metaXml, string contentBody)
    {
        return Utf8($"""<?xml version="1.0" encoding="UTF-8"?><office:document xmlns:office="{OfficeNs}" xmlns:meta="{MetaNs}" xmlns:dc="{DcNs}" xmlns:text="{TextNs}" xmlns:xlink="{XlinkNs}" office:version="1.3" office:mimetype="{OdfPresentation}"><office:meta>{metaXml}</office:meta><office:body>{contentBody}</office:body></office:document>""");
    }

    public static byte[] Record(ushort versionInstance, ushort type, byte[] payload)
    {
        byte[] result = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(0), versionInstance);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(result.AsSpan(8));
        return result;
    }

    public static byte[] CString(ushort instance, string text)
    {
        return Record((ushort)(instance << 4), 0x0FBA, Encoding.Unicode.GetBytes(text));
    }

    /// <summary>A property set stream ([MS-OLEPS]) with one property set per entry; string properties are ANSI.</summary>
    public static byte[] PropertySetStream(params (uint Id, object Value)[][] sets)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write((ushort)0xFFFE);
        writer.Write((ushort)0);
        writer.Write(0u);
        writer.Write(new byte[16]);
        writer.Write((uint)sets.Length);
        int headerSize = 28 + (sets.Length * 20);
        List<byte[]> bodies = [];
        foreach ((uint Id, object Value)[] set in sets)
        {
            bodies.Add(PropertySetBody(set));
        }

        int offset = headerSize;
        for (int i = 0; i < sets.Length; i++)
        {
            writer.Write(new byte[16]);
            writer.Write((uint)offset);
            offset += bodies[i].Length;
        }

        foreach (byte[] body in bodies)
        {
            writer.Write(body);
        }

        return stream.ToArray();
    }

    public static byte[] SummaryInformation(string? author, string? lastAuthor, string? application = null, bool thumbnail = false)
    {
        List<(uint, object)> properties = [(1u, (short)1252)];
        if (author is not null)
        {
            properties.Add((4u, author));
        }

        if (lastAuthor is not null)
        {
            properties.Add((8u, lastAuthor));
        }

        if (application is not null)
        {
            properties.Add((18u, application));
        }

        if (thumbnail)
        {
            properties.Add((17u, 7));
        }

        return PropertySetStream(properties.ToArray());
    }

    public static byte[] DocumentSummaryInformation(string? company, string? manager, int userDefined = 0)
    {
        List<(uint, object)> standard = [(1u, (short)1252)];
        if (manager is not null)
        {
            standard.Add((14u, manager));
        }

        if (company is not null)
        {
            standard.Add((15u, company));
        }

        if (userDefined == 0)
        {
            return PropertySetStream(standard.ToArray());
        }

        List<(uint, object)> custom = [(0u, 1), (1u, (short)1252)];
        for (int i = 0; i < userDefined; i++)
        {
            custom.Add(((uint)(2 + i), "value"));
        }

        return PropertySetStream(standard.ToArray(), custom.ToArray());
    }
    public static byte[] CurrentUser(string userName)
    {
        byte[] name = Encoding.Latin1.GetBytes(userName);
        byte[] data = new byte[28 + name.Length + 4 + (name.Length * 2)];
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)(data.Length - 8));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), 0xE391C05F);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(20), (ushort)name.Length);
        name.CopyTo(data, 28);
        return data;
    }

    private static byte[] PropertySetBody((uint Id, object Value)[] properties)
    {
        List<byte[]> values = [];
        foreach ((uint _, object value) in properties)
        {
            values.Add(value switch
            {
                short number => [2, 0, 0, 0, .. BitConverter.GetBytes(number), 0, 0],
                int number => [3, 0, 0, 0, .. BitConverter.GetBytes(number)],
                string text => AnsiString(text),
                _ => throw new InvalidOperationException("unsupported property value"),
            });
        }

        int tableSize = 8 + (properties.Length * 8);
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        int offset = tableSize;
        int total = tableSize + values.Sum(static v => v.Length);
        writer.Write((uint)total);
        writer.Write((uint)properties.Length);
        for (int i = 0; i < properties.Length; i++)
        {
            writer.Write(properties[i].Id);
            writer.Write((uint)offset);
            offset += values[i].Length;
        }

        foreach (byte[] value in values)
        {
            writer.Write(value);
        }

        return stream.ToArray();
    }

    private static byte[] AnsiString(string text)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        int length = bytes.Length + 1;
        int padded = (length + 3) & ~3;
        byte[] result = new byte[8 + padded];
        result[0] = 0x1E;
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)length);
        bytes.CopyTo(result, 8);
        return result;
    }
}

/// <summary>The outcome of one run of the tool.</summary>
internal sealed record ToolResult(int ExitCode, string Output, string Error);

/// <summary>A temporary repository for tests of the corpus tool: the committed manifest schema, a local store and a place for incoming files.</summary>
internal sealed class CorpusRepo : IDisposable
{
    public const string Today = "2026-12-11";

    private readonly TestTempDirectory _directory = new();

    public CorpusRepo()
    {
        Directory.CreateDirectory(_directory.GetPath("corpus"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Corpus", "manifest.schema.json"), _directory.GetPath("corpus", "manifest.schema.json"));
    }

    public string Root => _directory.Path;

    public string StoreDirectory => _directory.GetPath("store");

    public CorpusLayout Layout => new(Root);

    public string Incoming(string name, byte[] content)
    {
        return _directory.WriteAllBytes("incoming/" + name, content);
    }

    public string WriteText(string relativePath, string content)
    {
        return _directory.WriteAllText(relativePath, content);
    }

    public string ReadText(string relativePath)
    {
        return File.ReadAllText(_directory.GetPath(relativePath.Split('/')));
    }

    public string ManifestPath(string group)
    {
        return _directory.GetPath("corpus", "manifest", group + ".json");
    }

    public string ManifestText(string group)
    {
        return File.ReadAllText(ManifestPath(group));
    }

    public JsonDocument ManifestJson(string group)
    {
        return JsonDocument.Parse(File.ReadAllBytes(ManifestPath(group)));
    }

    public static JsonElement EntryOf(JsonDocument manifest, string id)
    {
        return manifest.RootElement.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("id").GetString() == id);
    }

    public ToolResult Run(params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        string[] all = ["--root", Root, .. args];
        int exitCode = Cli.Run(all, output, error, Root);
        return new ToolResult(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Runs <c>add</c> with the given options after the file; the store and the added date are set.</summary>
    public ToolResult Add(string file, string group, string name, string license, string source, params string[] extra)
    {
        return Run(["--store", StoreDirectory, "add", file, "--group", group, "--name", name, "--license", license, "--source", source, "--added", Today, .. extra]);
    }

    /// <summary>Writes a manifest of the given entries without going through <c>add</c>, so that a test can hold entries <c>add</c> would refuse.</summary>
    public void WriteManifest(string group, params JsonObject[] entries)
    {
        JsonObject root = new()
        {
            ["$schema"] = "../manifest.schema.json",
            ["group"] = group,
            ["entries"] = new JsonArray([.. entries.OrderBy(static e => e["id"]!.GetValue<string>(), StringComparer.Ordinal).Select(static e => (JsonNode?)e)]),
        };
        Directory.CreateDirectory(_directory.GetPath("corpus", "manifest"));
        File.WriteAllBytes(ManifestPath(group), ManifestWriter.Write(root));
    }

    public static JsonObject Entry(string id, string sha256, string license = "MIT", string source = "team", string producer = "PowerPoint", bool reviewed = false, bool redistributable = false, string attribution = "none")
    {
        return new JsonObject
        {
            ["id"] = id,
            ["sha256"] = sha256,
            ["size"] = 1,
            ["format"] = "pptx",
            ["source"] = source,
            ["license"] = license,
            ["attribution"] = attribution,
            ["producer"] = new JsonObject { ["application"] = producer, ["version"] = "16.0", ["build"] = "1" },
            ["tags"] = new JsonArray(),
            ["manualTags"] = new JsonArray(),
            ["expectations"] = new JsonObject { ["opensWithoutRepair"] = true, ["schemaValid"] = true, ["knownIssues"] = new JsonArray() },
            ["redistributable"] = redistributable,
            ["privacyReview"] = reviewed
                ? new JsonObject { ["reviewer"] = "A. Maintainer", ["date"] = "2026-12-01" }
                : new JsonObject { ["reviewer"] = null, ["date"] = null },
            ["added"] = "2026-12-01",
            ["status"] = "active",
        };
    }

    public static string Sha256Of(byte[] bytes)
    {
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
    }

    public void Dispose()
    {
        _directory.Dispose();
    }
}
