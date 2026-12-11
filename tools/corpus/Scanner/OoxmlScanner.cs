using System.IO.Compression;
using System.Xml;

namespace PowerSharp.CorpusTool;

/// <summary>
/// Scans an Open Packaging Conventions package (PPTX and its relatives): content types, parts, relationships,
/// namespaces, elements, conformance class, macros and embedded objects (FR-TST-044). The tag scheme is documented
/// on <see cref="Scanner"/>.
/// </summary>
internal static class OoxmlScanner
{
    private const string ContentTypesPart = "[Content_Types].xml";
    private const string PackageRelationships = "_rels/.rels";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string TransitionalRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string StrictPrefix = "http://purl.oclc.org/ooxml/";
    private const string TransitionalPrefix = "http://schemas.openxmlformats.org/";

    private static readonly Dictionary<string, string> s_formats = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml"] = "pptx",
        ["application/vnd.openxmlformats-officedocument.presentationml.template.main+xml"] = "potx",
        ["application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml"] = "ppsx",
        ["application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml"] = "pptm",
        ["application/vnd.ms-powerpoint.template.macroEnabled.main+xml"] = "potm",
        ["application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml"] = "ppsm",
        ["application/vnd.ms-powerpoint.addin.macroEnabled.main+xml"] = "ppam",
    };

    /// <summary>Scans an OPC package.</summary>
    /// <param name="package">The ZIP entries.</param>
    /// <param name="context">The scan.</param>
    /// <returns>The format: <c>pptx</c>, <c>potx</c>, <c>ppsx</c>, <c>pptm</c>, <c>potm</c>, <c>ppsm</c>, <c>ppam</c> or <c>unknown</c>.</returns>
    public static string Scan(ZipPackage package, ScanContext context)
    {
        TagSet tags = context.Tags;
        if (package.Entries.Any(static e => e.IsEncrypted))
        {
            tags.Add("encrypted:zip");
        }

        // Content types: defaults by extension, overrides by part name.
        Dictionary<string, string> defaults = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> overrides = new(StringComparer.OrdinalIgnoreCase);
        ZipArchiveEntry? contentTypes = package.Find(ContentTypesPart);
        if (contentTypes is not null)
        {
            context.Guard(() => ReadXml(contentTypes, context, reader =>
            {
                if (reader.NamespaceURI != ContentTypesNamespace)
                {
                    return;
                }

                string? type = reader.GetAttribute("ContentType");
                if (type is null)
                {
                    return;
                }

                if (reader.LocalName == "Default" && reader.GetAttribute("Extension") is { } extension)
                {
                    defaults.TryAdd(extension, type);
                }
                else if (reader.LocalName == "Override" && reader.GetAttribute("PartName") is { } partName)
                {
                    overrides.TryAdd(partName, type);
                }
            }));
        }

        // The package relationships name the main part.
        string? mainPart = null;
        ZipArchiveEntry? packageRelationships = package.Find(PackageRelationships);
        if (packageRelationships is not null)
        {
            context.Guard(() => ReadXml(packageRelationships, context, reader => HandleRelationship(reader, context, "/", ref mainPart)));
        }

        string? mainContentType = null;
        string? mainNamespace = null;
        HashSet<string> contentTypeValues = new(StringComparer.OrdinalIgnoreCase);
        foreach (ZipArchiveEntry entry in package.Entries)
        {
            if (entry.FullName == ContentTypesPart)
            {
                continue;
            }

            string partName = "/" + entry.FullName;
            tags.Add("part:", Scanner.NormalizePartName(partName));
            string? type = overrides.TryGetValue(partName, out string? overridden) ? overridden : DefaultFor(entry.FullName, defaults);
            if (type is null)
            {
                tags.Add("scan:no-content-type");
            }
            else
            {
                tags.Add("ct:", type);
                contentTypeValues.Add(type);
                AddContentTypeFeatures(type, tags);
            }

            bool isMain = mainPart is not null && IsSamePart(mainPart, partName);
            if (isMain)
            {
                mainContentType = type;
            }

            if (entry.FullName == PackageRelationships)
            {
                continue;
            }

            bool isRelationships = partName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
            if (!isRelationships && !IsXml(type, partName))
            {
                continue;
            }

            string? ignored = null;
            XmlRoot? root = null;
            context.Guard(() => root = ReadXml(
                entry,
                context,
                isRelationships ? reader => HandleRelationship(reader, context, partName, ref ignored) : null));
            if (isMain && root is not null)
            {
                mainNamespace = root.Namespace;
            }
        }

        string format = "unknown";
        if (mainContentType is not null && s_formats.TryGetValue(mainContentType, out string? known))
        {
            format = known;
        }
        else if (mainContentType is null)
        {
            // No usable main-part relationship: fall back on the content types present.
            foreach (KeyValuePair<string, string> pair in s_formats.OrderBy(static p => p.Value, StringComparer.Ordinal))
            {
                if (contentTypeValues.Contains(pair.Key))
                {
                    format = pair.Value;
                    break;
                }
            }
        }

        tags.Add("conformance:" + Conformance(mainNamespace));
        return format;
    }

    private static string Conformance(string? mainNamespace)
    {
        if (mainNamespace is not null && mainNamespace.StartsWith(StrictPrefix, StringComparison.Ordinal))
        {
            return "ooxml-strict";
        }

        if (mainNamespace is not null && mainNamespace.StartsWith(TransitionalPrefix, StringComparison.Ordinal))
        {
            return "ooxml-transitional";
        }

        return "ooxml-unknown";
    }

    private static XmlRoot? ReadXml(ZipArchiveEntry entry, ScanContext context, Action<XmlReader>? onElement)
    {
        using Stream stream = context.OpenLimited(entry, context.Limits.MaxPartBytes);
        return XmlFeatures.Collect(stream, context, onElement);
    }

    private static string? DefaultFor(string entryName, Dictionary<string, string> defaults)
    {
        int dot = entryName.LastIndexOf('.');
        int slash = entryName.LastIndexOf('/');
        return dot > slash && dot < entryName.Length - 1 && defaults.TryGetValue(entryName[(dot + 1)..], out string? type) ? type : null;
    }

    private static bool IsXml(string? contentType, string partName)
    {
        if (contentType is not null)
        {
            return contentType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)
                || contentType.Equals("application/xml", StringComparison.OrdinalIgnoreCase)
                || contentType.Equals("text/xml", StringComparison.OrdinalIgnoreCase);
        }

        return partName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSamePart(string target, string partName)
    {
        string resolved = target.StartsWith('/') ? target : "/" + target;
        if (string.Equals(resolved, partName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            return string.Equals(Uri.UnescapeDataString(resolved), partName, StringComparison.OrdinalIgnoreCase);
        }
        catch (UriFormatException)
        {
            return false;
        }
    }

    private static void HandleRelationship(XmlReader reader, ScanContext context, string sourcePart, ref string? mainPart)
    {
        if (reader.NamespaceURI != RelationshipsNamespace || reader.LocalName != "Relationship")
        {
            return;
        }

        string? type = reader.GetAttribute("Type");
        if (type is null)
        {
            return;
        }

        bool external = string.Equals(reader.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase);
        TagSet tags = context.Tags;
        tags.Add(external ? "rel-external:" : "rel:", type);

        string? kind = KindOf(type);
        switch (kind)
        {
            case "oleObject":
                tags.Add(external ? "embedded:ole-link" : "embedded:ole");
                break;
            case "package":
                tags.Add("embedded:package");
                break;
            case "control":
                tags.Add("embedded:activex");
                break;
            case "vbaProject":
                tags.Add("macro:vba");
                break;
            case "vbaProjectSignature" or "vbaProjectSignatureAgile":
                tags.Add("macro:vba-signature");
                break;
            case "officeDocument" when sourcePart == "/" && !external && mainPart is null:
                mainPart = reader.GetAttribute("Target");
                break;
            default:
                break;
        }
    }

    private static string? KindOf(string type)
    {
        if (type.StartsWith(TransitionalRelationships, StringComparison.Ordinal))
        {
            return type[TransitionalRelationships.Length..];
        }

        if (type.StartsWith(StrictRelationships, StringComparison.Ordinal))
        {
            return type[StrictRelationships.Length..];
        }

        // Microsoft extension relationships live under another root but end the same way.
        int slash = type.LastIndexOf('/');
        return slash >= 0 && type.StartsWith("http://schemas.microsoft.com/office/", StringComparison.Ordinal) ? type[(slash + 1)..] : null;
    }

    private static void AddContentTypeFeatures(string type, TagSet tags)
    {
        if (type.Equals("application/vnd.ms-office.vbaProject", StringComparison.OrdinalIgnoreCase))
        {
            tags.Add("macro:vba");
        }
        else if (type.Equals("application/vnd.ms-office.vbaProjectSignature", StringComparison.OrdinalIgnoreCase))
        {
            tags.Add("macro:vba-signature");
        }
        else if (type.Equals("application/vnd.openxmlformats-officedocument.oleObject", StringComparison.OrdinalIgnoreCase))
        {
            tags.Add("embedded:ole");
        }
        else if (type.StartsWith("application/vnd.ms-office.activeX", StringComparison.OrdinalIgnoreCase))
        {
            tags.Add("embedded:activex");
        }
    }
}
