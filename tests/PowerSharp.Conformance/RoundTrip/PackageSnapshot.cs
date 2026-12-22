// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// The parts, content types and relationships of a package, read from its bytes. This reader is the runtime's <see cref="ZipArchive"/> and <see cref="XmlReader"/> and the few rules of
/// ECMA-376-2 below, and nothing of PowerSharp.Packaging: the harness must not see a package through the code it tests.
/// </summary>
internal sealed class PackageSnapshot
{
    /// <summary>The source of the relationships of the package itself.</summary>
    public const string PackageSource = "/";

    private const string ContentTypesEntry = "[Content_Types].xml";

    private static readonly XNamespace s_contentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace s_relationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    private readonly Dictionary<string, PackagePart> _parts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _partNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _defaults = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _overrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<PackageRelationship>> _relationshipsBySource = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _hosts = new(StringComparer.Ordinal);

    private PackageSnapshot(ZipArchive archive)
    {
        Comment = archive.Comment;
        List<string> order = [];
        List<string> directories = [];
        byte[]? contentTypes = null;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            order.Add(entry.FullName);
            if (entry.FullName.EndsWith('/'))
            {
                directories.Add(entry.FullName);
                continue;
            }

            byte[] data = Read(entry);
            if (string.Equals(entry.FullName, ContentTypesEntry, StringComparison.OrdinalIgnoreCase))
            {
                contentTypes = contentTypes is null ? data : throw new InvalidDataException("The package has two entries " + ContentTypesEntry + ".");
                continue;
            }

            // The names of the report are part names, which start with a slash. Two entries that differ only in case are one part name (ECMA-376-2), so neither is the part.
            string name = "/" + entry.FullName;
            if (!_partNames.TryAdd(name, name))
            {
                throw new InvalidDataException("The package has two entries for the part " + name + ".");
            }

            _parts.Add(name, new PackagePart(name, data, entry.CompressedLength, entry.LastWriteTime.DateTime));
        }

        EntryOrder = order;
        Directories = directories;
        ReadContentTypes(contentTypes ?? throw new InvalidDataException("The package has no entry " + ContentTypesEntry + "."));
        foreach (PackagePart part in _parts.Values)
        {
            (part.ContentType, part.ContentTypeForm) = ResolveContentType(part.Name);
        }

        foreach (PackagePart part in _parts.Values.Where(static p => p.RelationshipSource is not null))
        {
            ReadRelationships(part);
        }
    }

    /// <summary>Gets the parts by name, without the content types item.</summary>
    public IReadOnlyDictionary<string, PackagePart> Parts => _parts;

    /// <summary>Gets the comment of the archive.</summary>
    public string Comment { get; }

    /// <summary>Gets the names of all entries in the order of the central directory.</summary>
    public IReadOnlyList<string> EntryOrder { get; }

    /// <summary>Gets the entries whose name ends with a slash, which are no parts.</summary>
    public IReadOnlyList<string> Directories { get; }

    /// <summary>Gets the sources that have a relationships part.</summary>
    public IReadOnlyCollection<string> Sources => _relationshipsBySource.Keys;

    /// <summary>Gets the content type entries that no part uses.</summary>
    /// <returns>Their text, sorted.</returns>
    public IReadOnlyList<string> UnusedContentTypes()
    {
        HashSet<string> used = new(_parts.Values.Select(static p => p.ContentTypeForm), StringComparer.OrdinalIgnoreCase);
        return [.. _defaults.Select(static d => DefaultForm(d.Key) + " = " + d.Value).Concat(_overrides.Select(static o => OverrideForm(o.Key) + " = " + o.Value))
            .Where(text => !used.Contains(text[..text.IndexOf(" = ", StringComparison.Ordinal)])).Order(StringComparer.Ordinal)];
    }

    /// <summary>Reads a package.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="InvalidDataException">The bytes are no archive, or the archive is no package whose parts can be told apart.</exception>
    public static PackageSnapshot Read(byte[] data)
    {
        using var archive = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
        try
        {
            return new PackageSnapshot(archive);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("The content types or the relationships cannot be read: " + ex.Message, ex);
        }
    }

    /// <summary>Gets the relationships of a source in their order.</summary>
    /// <param name="source">A part name, or <see cref="PackageSource"/>.</param>
    /// <returns>The relationships; none when the source has no relationships part.</returns>
    public IReadOnlyList<PackageRelationship> RelationshipsOf(string source)
    {
        return _relationshipsBySource.TryGetValue(source, out IReadOnlyList<PackageRelationship>? relationships) ? relationships : [];
    }

    /// <summary>
    /// Gives what each relationship ID means in the XML of a part: the relationship of the part itself and, when it has none of that ID, those of the parts that refer to it. The
    /// second case is the drawing that a diagram data part names with a relationship of its slide (spec 18 SR-SMA-030).
    /// </summary>
    /// <param name="part">The part name.</param>
    /// <returns>The relationship key of each ID.</returns>
    public IReadOnlyDictionary<string, string> MeaningOfIds(string part)
    {
        Dictionary<string, string> meanings = new(StringComparer.Ordinal);
        foreach (PackageRelationship relationship in RelationshipsOf(part))
        {
            meanings.Add(relationship.Id, relationship.Key);
        }

        if (_hosts.TryGetValue(part, out List<string>? hosts))
        {
            var foreign = hosts.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .SelectMany(host => RelationshipsOf(host).Select(relationship => (relationship.Id, Meaning: host + ": " + relationship.Key)))
                .Where(x => !meanings.ContainsKey(x.Id))
                .GroupBy(static x => x.Id, static x => x.Meaning, StringComparer.Ordinal).ToList();
            foreign.ForEach(group => meanings.Add(group.Key, string.Join(" and ", group)));
        }

        return meanings;
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static XElement Parse(byte[] data, XName root)
    {
        using var reader = XmlReader.Create(new MemoryStream(data, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var element = XElement.Load(reader);
        return element.Name == root ? element : throw new InvalidDataException("The root element is " + element.Name + " and not " + root + ".");
    }

    private static string Required(XElement element, string attribute)
    {
        return (string?)element.Attribute(attribute) ?? throw new InvalidDataException("An element " + element.Name.LocalName + " has no attribute " + attribute + ".");
    }

    private static string DefaultForm(string extension)
    {
        return "Default " + extension;
    }

    private static string OverrideForm(string part)
    {
        return "Override " + part;
    }

    private void ReadContentTypes(byte[] data)
    {
        foreach (XElement element in Parse(data, s_contentTypes + "Types").Elements())
        {
            bool added = element.Name == s_contentTypes + "Default" ? _defaults.TryAdd(Required(element, "Extension"), Required(element, "ContentType"))
                : element.Name == s_contentTypes + "Override" ? _overrides.TryAdd(Required(element, "PartName"), Required(element, "ContentType"))
                : throw new InvalidDataException("The content types have an element " + element.Name + ".");
            if (!added)
            {
                throw new InvalidDataException("The content types have two entries for " + (string?)element.FirstAttribute + ".");
            }
        }
    }

    private (string? Type, string Form) ResolveContentType(string part)
    {
        if (_overrides.TryGetValue(part, out string? type))
        {
            return (type, OverrideForm(part));
        }

        int dot = part.LastIndexOf('.');
        string extension = dot > part.LastIndexOf('/') ? part[(dot + 1)..] : string.Empty;
        return _defaults.TryGetValue(extension, out type) ? (type, DefaultForm(extension)) : (null, "none");
    }

    private void ReadRelationships(PackagePart part)
    {
        string source = part.RelationshipSource!;
        List<PackageRelationship> relationships = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (XElement element in Parse(part.Data, s_relationships + "Relationships").Elements())
        {
            if (element.Name != s_relationships + "Relationship")
            {
                throw new InvalidDataException(part.Name + " has an element " + element.Name + ".");
            }

            PackageRelationship relationship = ReadRelationship(element, source);
            relationships.Add(ids.Add(relationship.Id) ? relationship : throw new InvalidDataException(part.Name + " has two relationships " + relationship.Id + "."));
            if (relationship.TargetPart is not null)
            {
                if (!_hosts.TryGetValue(relationship.TargetPart, out List<string>? hosts))
                {
                    _hosts.Add(relationship.TargetPart, hosts = []);
                }

                hosts.Add(source);
            }
        }

        _relationshipsBySource.Add(source, relationships);
    }

    private PackageRelationship ReadRelationship(XElement element, string source)
    {
        string target = Required(element, "Target");
        string mode = (string?)element.Attribute("TargetMode") ?? "Internal";
        string? targetPart = null;
        string meaning = target;
        if (string.Equals(mode, "Internal", StringComparison.Ordinal))
        {
            int hash = target.IndexOf('#', StringComparison.Ordinal);
            string fragment = hash < 0 ? string.Empty : target[hash..];
            string path = Absolute(source, hash < 0 ? target : target[..hash]);
            targetPart = _partNames.GetValueOrDefault(path) ?? _partNames.GetValueOrDefault(Uri.UnescapeDataString(path));
            meaning = (targetPart ?? path + " (no such part)") + fragment;
        }

        // Anything else on the element is part of what the relationship says.
        string more = string.Concat(element.Attributes()
            .Where(static a => !a.IsNamespaceDeclaration && !(a.Name.Namespace == XNamespace.None && a.Name.LocalName is "Id" or "Type" or "Target" or "TargetMode"))
            .Select(static a => " " + a.Name + "=" + a.Value).Order(StringComparer.Ordinal));
        return new PackageRelationship(Required(element, "Id"), Required(element, "Type") + " " + mode + " " + meaning + more, target, targetPart);
    }

    // RFC 3986 section 5.3 for the only case there is here: a path relative to the folder of the source, or absolute.
    private static string Absolute(string source, string target)
    {
        if (target.Length == 0)
        {
            return source;
        }

        List<string> segments = target[0] == '/' ? [] : [.. source[..source.LastIndexOf('/')].Split('/', StringSplitOptions.RemoveEmptyEntries)];
        foreach (string segment in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == "..")
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        StringBuilder path = new();
        segments.ForEach(s => path.Append('/').Append(s));
        return path.ToString();
    }
}

/// <summary>One part.</summary>
internal sealed class PackagePart(string name, byte[] data, long compressedLength, DateTime time)
{
    public string Name { get; } = name;

    public byte[] Data { get; } = data;

    public long CompressedLength { get; } = compressedLength;

    public DateTime Time { get; } = time;

    /// <summary>Gets or sets the resolved content type; <see langword="null"/> when no entry gives one.</summary>
    public string? ContentType { get; set; }

    /// <summary>Gets or sets the entry that gives the content type.</summary>
    public string ContentTypeForm { get; set; } = string.Empty;

    /// <summary>Gets the part whose relationships this part holds (<c>/</c> for the package), or <see langword="null"/> when it is no relationships part.</summary>
    public string? RelationshipSource { get; } = SourceOf(name);

    /// <summary>Gets whether the semantic diff compares the part. An image is compared byte by byte also when it is an SVG document, because the library keeps images as they are.</summary>
    public bool IsXml
    {
        get
        {
            string type = (ContentType ?? string.Empty).Split(';')[0].Trim();
            return !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                && (type.EndsWith("+xml", StringComparison.OrdinalIgnoreCase) || type.EndsWith("/xml", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Gets whether the part is a VML drawing, whose content type does not say that it is XML and which need not be well-formed.</summary>
    public bool IsVml => string.Equals(ContentType, "application/vnd.openxmlformats-officedocument.vmlDrawing", StringComparison.OrdinalIgnoreCase);

    private static string? SourceOf(string name)
    {
        const string Folder = "/_rels/";
        int file = name.LastIndexOf('/') + 1;
        return name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase) && name.AsSpan(0, file).EndsWith(Folder, StringComparison.OrdinalIgnoreCase)
            ? string.Concat(name.AsSpan(0, file - Folder.Length + 1), name.AsSpan(file, name.Length - file - ".rels".Length))
            : null;
    }
}

/// <summary>One relationship.</summary>
/// <param name="Id">The ID.</param>
/// <param name="Key">The type, the mode and the target (a part by its name, however the target spells it), and any further attribute: what the relationship means without its ID.</param>
/// <param name="Target">The target as written.</param>
/// <param name="TargetPart">The part it leads to, if there is one.</param>
internal sealed record PackageRelationship(string Id, string Key, string Target, string? TargetPart);
