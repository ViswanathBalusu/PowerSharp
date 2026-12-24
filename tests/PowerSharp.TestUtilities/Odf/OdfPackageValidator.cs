// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Testing.Odf;

/// <summary>
/// Checks the package rules of ODF 1.3 Part 2 and the names of Part 3 that need no schema (spec 23 FR-ODP-432): the place and the storage of <c>mimetype</c>, the
/// manifest against the entries and their media types, the version attributes, and that styles, pages and references are unique and resolve. It uses the ZIP and
/// XML readers of .NET and none of the readers under test.
/// </summary>
public static class OdfPackageValidator
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string Template = "application/vnd.oasis.opendocument.presentation-template";
    private const string ManifestPath = "META-INF/manifest.xml";
    private const string MimetypePath = "mimetype";
    private const uint LocalHeader = 0x04034B50;

    private static readonly XNamespace s_manifest = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace s_presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";

    private static readonly Dictionary<string, string> s_mediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xml"] = "text/xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".svg"] = "image/svg+xml",
    };

    /// <summary>Checks a package.</summary>
    /// <param name="package">The bytes of the package.</param>
    /// <returns>One line for each broken rule, which begins with the name of the rule; empty for a package that keeps them all.</returns>
    public static IReadOnlyList<string> Validate(byte[] package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var findings = new List<string>();
        string? mimetype = CheckMimetype(package, findings);
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (!entries.TryAdd(entry.FullName, entry))
            {
                findings.Add("entry.unique: " + entry.FullName);
            }
        }

        CheckManifest(entries, mimetype, findings, out bool isEncrypted);
        if (!isEncrypted)
        {
            CheckParts(entries, findings);
        }

        return findings;
    }

    /// <summary>Checks a flat document.</summary>
    /// <param name="document">The bytes of the document.</param>
    /// <returns>One line for each broken rule.</returns>
    public static IReadOnlyList<string> ValidateFlat(byte[] document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var findings = new List<string>();
        XElement root = Load(new MemoryStream(document, writable: false));
        if (root.Name != s_office + "document")
        {
            findings.Add("flat.root: " + root.Name);
        }

        if ((string?)root.Attribute(s_office + "mimetype") != Presentation)
        {
            findings.Add("mimetype.value: " + (string?)root.Attribute(s_office + "mimetype"));
        }

        CheckVersion(root, "document", findings);
        CheckNames([root], root, findings);
        return findings;
    }

    // The media type can be read at a fixed place of the file: the first entry, stored, without an extra field (Part 2, section 3.3).
    private static string? CheckMimetype(byte[] package, List<string> findings)
    {
        ReadOnlySpan<byte> bytes = package;
        if (bytes.Length < 30 || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != LocalHeader)
        {
            findings.Add("mimetype.first: the file does not begin with an entry");
            return null;
        }

        int name = BinaryPrimitives.ReadUInt16LittleEndian(bytes[26..]);
        int extra = BinaryPrimitives.ReadUInt16LittleEndian(bytes[28..]);
        if (bytes.Length < 30 + name + extra || Encoding.UTF8.GetString(bytes.Slice(30, name)) != MimetypePath)
        {
            findings.Add("mimetype.first: the first entry is not mimetype");
            return null;
        }

        if (extra != 0)
        {
            findings.Add("mimetype.extra: the entry has an extra field");
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]) != 0)
        {
            findings.Add("mimetype.stored: the entry is compressed");
            return null;
        }

        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(MimetypePath)!.Open(), Encoding.ASCII);
        string value = reader.ReadToEnd();
        if (value is not (Presentation or Template))
        {
            findings.Add("mimetype.value: " + value);
        }

        return value;
    }

    private static void CheckManifest(Dictionary<string, ZipArchiveEntry> entries, string? mimetype, List<string> findings, out bool isEncrypted)
    {
        isEncrypted = false;
        if (!entries.TryGetValue(ManifestPath, out ZipArchiveEntry? entry))
        {
            findings.Add("manifest.missing: " + ManifestPath);
            return;
        }

        XElement manifest = Load(entry.Open());
        if ((string?)manifest.Attribute(s_manifest + "version") is null)
        {
            findings.Add("version.missing: " + ManifestPath);
        }

        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (XElement file in manifest.Elements(s_manifest + "file-entry"))
        {
            string path = (string?)file.Attribute(s_manifest + "full-path") ?? string.Empty;
            string? mediaType = (string?)file.Attribute(s_manifest + "media-type");
            isEncrypted |= file.Element(s_manifest + "encryption-data") is not null;
            if (!listed.Add(path))
            {
                findings.Add("manifest.unique: " + path);
            }

            if (path == "/")
            {
                if (mediaType != mimetype)
                {
                    findings.Add("manifest.root: " + mediaType);
                }
            }
            else if (!path.EndsWith('/'))
            {
                if (!entries.ContainsKey(path))
                {
                    findings.Add("manifest.dangling: " + path);
                }

                if (mediaType is null || (s_mediaTypes.TryGetValue(Path.GetExtension(path), out string? expected) && mediaType != expected && !mediaType.EndsWith("+xml", StringComparison.Ordinal)))
                {
                    findings.Add("manifest.mediaType: " + path + " is " + mediaType);
                }
            }
        }

        if (!listed.Contains("/"))
        {
            findings.Add("manifest.root: there is no entry for the package");
        }

        foreach (string path in entries.Keys)
        {
            if (path != MimetypePath && !path.StartsWith("META-INF/", StringComparison.Ordinal) && !listed.Contains(path) && !path.EndsWith('/'))
            {
                findings.Add("manifest.incomplete: " + path);
            }
        }
    }

    private static void CheckParts(Dictionary<string, ZipArchiveEntry> entries, List<string> findings)
    {
        var parts = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (string name in new[] { "content.xml", "styles.xml", "meta.xml", "settings.xml" })
        {
            if (!entries.TryGetValue(name, out ZipArchiveEntry? entry))
            {
                if (name is "content.xml")
                {
                    findings.Add("part.missing: " + name);
                }

                continue;
            }

            XElement root = Load(entry.Open());
            CheckVersion(root, name, findings);
            parts.Add(name, root);
        }

        if (parts.TryGetValue("content.xml", out XElement? content))
        {
            CheckNames(parts.TryGetValue("styles.xml", out XElement? styles) ? [content, styles] : [content], content, findings);
        }

        foreach (XElement part in parts.Values)
        {
            foreach (string? link in part.Descendants().Select(static element => (string?)element.Attribute(s_xlink + "href")))
            {
                if (link is { Length: > 0 } && link[0] != '#' && !link.Contains(':', StringComparison.Ordinal) && !link.StartsWith("..", StringComparison.Ordinal)
                    && !entries.ContainsKey(Uri.UnescapeDataString(link)) && !entries.ContainsKey(Trim(link) + "/content.xml") && !entries.ContainsKey(Trim(link)))
                {
                    findings.Add("link.dangling: " + link);
                }
            }
        }
    }

    private static string Trim(string link)
    {
        string path = Uri.UnescapeDataString(link);
        return path.StartsWith("./", StringComparison.Ordinal) ? path[2..] : path;
    }

    private static void CheckVersion(XElement root, string name, List<string> findings)
    {
        if ((string?)root.Attribute(s_office + "version") is not ("1.2" or "1.3" or "1.4"))
        {
            findings.Add("version.missing: " + name);
        }
    }

    private static void CheckNames(IReadOnlyList<XElement> parts, XElement content, List<string> findings)
    {
        var common = new HashSet<string>(StringComparer.Ordinal);
        foreach (XElement part in parts)
        {
            CheckUnique(part.Elements(s_office + "styles").Elements(), common, "style", findings);
        }

        foreach (XElement part in parts)
        {
            // Automatic styles belong to their part.
            var known = new HashSet<string>(common, StringComparer.Ordinal);
            CheckUnique(part.Elements(s_office + "automatic-styles").Elements(), known, "style", findings);
            foreach (XElement element in part.Descendants())
            {
                CheckReference(element, s_draw + "style-name", element.Name.LocalName is "page" or "master-page" or "notes" or "handout-master" ? "drawing-page" : "graphic", known, findings);
                CheckReference(element, s_presentation + "style-name", "presentation", known, findings);
                CheckReference(element, s_text + "style-name", element.Name.LocalName switch { "span" => "text", "list" => "list", _ => "paragraph" }, known, findings);
            }
        }

        var masters = new HashSet<string>(StringComparer.Ordinal);
        foreach (XElement master in parts.SelectMany(static part => part.Elements(s_office + "master-styles").Elements(s_style + "master-page")))
        {
            string name = (string?)master.Attribute(s_style + "name") ?? string.Empty;
            if (!masters.Add(name))
            {
                findings.Add("master.unique: " + name);
            }
        }

        var pages = new HashSet<string>(StringComparer.Ordinal);
        foreach (XElement page in content.Descendants(s_draw + "page"))
        {
            string? name = (string?)page.Attribute(s_draw + "name");
            if (name is not null && !pages.Add(name))
            {
                findings.Add("page.unique: " + name);
            }

            if ((string?)page.Attribute(s_draw + "master-page-name") is not { } master || !masters.Contains(master))
            {
                findings.Add("page.master: " + name);
            }
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? id in content.Descendants().Select(static element => (string?)element.Attribute(XNamespace.Xml + "id")))
        {
            if (id is not null && !ids.Add(id))
            {
                findings.Add("id.unique: " + id);
            }
        }
    }

    private static void CheckUnique(IEnumerable<XElement> styles, HashSet<string> known, string rule, List<string> findings)
    {
        foreach (XElement style in styles)
        {
            XAttribute? name = style.Attribute(s_style + "name") ?? style.Attribute(s_draw + "name");
            if (name is null)
            {
                continue;
            }

            string key = KindOf(style) + "|" + name.Value;
            if (!known.Add(key))
            {
                findings.Add(rule + ".unique: " + key);
            }
        }
    }

    private static string KindOf(XElement style)
    {
        return style.Name == s_style + "style" ? (string?)style.Attribute(s_style + "family") ?? string.Empty : style.Name == s_text + "list-style" ? "list" : style.Name.LocalName;
    }

    private static void CheckReference(XElement element, XName attribute, string family, HashSet<string> known, List<string> findings)
    {
        if ((string?)element.Attribute(attribute) is { Length: > 0 } name && !known.Contains(family + "|" + name))
        {
            findings.Add("style.dangling: " + family + "|" + name + " of " + element.Name.LocalName);
        }
    }

    private static XElement Load(Stream stream)
    {
        using (stream)
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XElement.Load(reader);
        }
    }
}
