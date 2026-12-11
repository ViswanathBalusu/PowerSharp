// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;

namespace PowerSharp.Testing.Builders;

/// <summary>The TargetMode of an OPC relationship (ECMA-376 Part 2, 9.3.2.2).</summary>
public enum OpcTargetMode
{
    /// <summary>The target is a part of the package; the TargetMode attribute is not written (it is the default).</summary>
    Internal,

    /// <summary>The target is outside the package; <c>TargetMode="External"</c> is written.</summary>
    External,
}

/// <summary>How a part is declared in the content types of a package (ECMA-376 Part 2, 10.1.2.2).</summary>
public enum OpcContentTypeRegistration
{
    /// <summary>An <c>Override</c> entry names the part (the default).</summary>
    Override,

    /// <summary>A <c>Default</c> entry names the extension of the part; the builder adds it when absent.</summary>
    Default,

    /// <summary>The part is not declared at all (a flat OPC part then has no <c>pkg:contentType</c>).</summary>
    None,
}

/// <summary>The kind of an entry of <c>[Content_Types].xml</c>.</summary>
public enum OpcContentTypeEntryKind
{
    /// <summary>A <c>Default</c> element keyed by file extension.</summary>
    Default,

    /// <summary>An <c>Override</c> element keyed by part name.</summary>
    Override,
}

/// <summary>One literal entry of <c>[Content_Types].xml</c>, written exactly as given.</summary>
public sealed class OpcContentTypeEntry
{
    private OpcContentTypeEntry(OpcContentTypeEntryKind kind, string key, string contentType)
    {
        Kind = kind;
        Key = key ?? throw new ArgumentNullException(nameof(key));
        ContentType = contentType ?? throw new ArgumentNullException(nameof(contentType));
    }

    /// <summary>Gets the kind of the entry.</summary>
    public OpcContentTypeEntryKind Kind { get; }

    /// <summary>Gets the extension (a <c>Default</c> entry) or the part name (an <c>Override</c> entry).</summary>
    public string Key { get; }

    /// <summary>Gets the content type.</summary>
    public string ContentType { get; }

    /// <summary>Creates a <c>Default</c> entry.</summary>
    /// <param name="extension">The extension without the dot.</param>
    /// <param name="contentType">The content type.</param>
    /// <returns>The entry.</returns>
    public static OpcContentTypeEntry ForExtension(string extension, string contentType)
    {
        return new(OpcContentTypeEntryKind.Default, extension, contentType);
    }

    /// <summary>Creates an <c>Override</c> entry.</summary>
    /// <param name="partName">The part name, with a leading slash.</param>
    /// <param name="contentType">The content type.</param>
    /// <returns>The entry.</returns>
    public static OpcContentTypeEntry ForPart(string partName, string contentType)
    {
        return new(OpcContentTypeEntryKind.Override, partName, contentType);
    }
}

/// <summary>
/// One relationship of a relationships part (ECMA-376 Part 2, 9.3). A default spec is valid; the properties let a test
/// omit or corrupt each attribute, including a <c>TargetMode</c> that the schema does not allow.
/// </summary>
public sealed class OpcRelationship
{
    /// <summary>Initializes a relationship.</summary>
    /// <param name="type">The relationship type URI.</param>
    /// <param name="target">The Target attribute, written verbatim (relative to the source part, or absolute with a leading slash).</param>
    public OpcRelationship(string type, string target)
    {
        Type = type ?? throw new ArgumentNullException(nameof(type));
        Target = target ?? throw new ArgumentNullException(nameof(target));
    }

    /// <summary>Gets or sets the Id; <see langword="null"/> assigns <c>rId</c> and the 1-based position in its list.</summary>
    public string? Id { get; set; }

    /// <summary>Gets or sets the relationship type.</summary>
    public string Type { get; set; }

    /// <summary>Gets or sets the Target attribute.</summary>
    public string Target { get; set; }

    /// <summary>Gets or sets the target mode; <see cref="OpcTargetMode.External"/> writes <c>TargetMode="External"</c>.</summary>
    public OpcTargetMode TargetMode { get; set; }

    /// <summary>Gets or sets text written as the TargetMode attribute instead (a bad value such as <c>Remote</c>, or a wrong case); it wins over <see cref="TargetMode"/>.</summary>
    public string? TargetModeText { get; set; }

    /// <summary>Gets or sets whether the Id attribute is left out.</summary>
    public bool OmitId { get; set; }

    /// <summary>Gets or sets whether the Type attribute is left out.</summary>
    public bool OmitType { get; set; }

    /// <summary>Gets or sets whether the Target attribute is left out.</summary>
    public bool OmitTarget { get; set; }
}

/// <summary>How <see cref="FlatOpcBuilder"/> stores the content of a part.</summary>
public enum FlatPartEncoding
{
    /// <summary>XML parts (built from a string, and relationships parts) as <c>pkg:xmlData</c>, all others as <c>pkg:binaryData</c>.</summary>
    Auto,

    /// <summary>Always <c>pkg:xmlData</c>; the content must be well-formed XML.</summary>
    XmlData,

    /// <summary>Always <c>pkg:binaryData</c> (base64), whatever the content.</summary>
    BinaryData,
}

/// <summary>Options of a part that only apply to the flat OPC format (<see cref="FlatOpcBuilder"/>).</summary>
public sealed class FlatPartOptions
{
    /// <summary>Gets or sets how the content is stored.</summary>
    public FlatPartEncoding Encoding { get; set; }

    /// <summary>Gets or sets whether the <c>pkg:name</c> attribute is left out.</summary>
    public bool OmitName { get; set; }

    /// <summary>Gets or sets whether the part has no <c>pkg:xmlData</c> or <c>pkg:binaryData</c> child.</summary>
    public bool OmitData { get; set; }

    /// <summary>Gets or sets the value of the optional <c>pkg:compression</c> attribute (for example <c>store</c>); <see langword="null"/> writes none.</summary>
    public string? Compression { get; set; }

    /// <summary>Gets or sets the value of the optional <c>pkg:padding</c> attribute; <see langword="null"/> writes none.</summary>
    public int? Padding { get; set; }
}

/// <summary>
/// One part of an OPC package for <see cref="OpcBuilder"/> and <see cref="FlatOpcBuilder"/>: a name, a content type and
/// bytes (or literal XML), the relationships whose source it is, and switches that omit or corrupt the structures
/// that describe it. Every switch changes exactly one thing, so a test builds exactly the defect it needs.
/// </summary>
public sealed class OpcPart
{
    private readonly List<OpcRelationship> _relationships = [];

    /// <summary>Initializes a part whose content is literal XML, stored as UTF-8 without a byte order mark exactly as given.</summary>
    /// <param name="partName">The part name with a leading slash, for example <c>/ppt/presentation.xml</c>.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="xml">The XML text.</param>
    public OpcPart(string partName, string contentType, string xml)
        : this(partName, contentType, PackageXml.Utf8.GetBytes(xml ?? throw new ArgumentNullException(nameof(xml))))
    {
        Xml = xml;
    }

    /// <summary>Initializes a part whose content is bytes.</summary>
    /// <param name="partName">The part name with a leading slash.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="data">The content.</param>
    public OpcPart(string partName, string contentType, byte[] data)
    {
        PartName = partName ?? throw new ArgumentNullException(nameof(partName));
        ContentType = contentType ?? throw new ArgumentNullException(nameof(contentType));
        Data = data ?? throw new ArgumentNullException(nameof(data));
    }

    /// <summary>Gets or sets the part name with a leading slash. It is not validated, so a test can use any name.</summary>
    public string PartName { get; set; }

    /// <summary>Gets or sets the content type of the part.</summary>
    public string ContentType { get; set; }

    /// <summary>Gets the content bytes.</summary>
    public byte[] Data { get; }

    /// <summary>Gets the literal XML the part was created from, or <see langword="null"/> for a byte part.</summary>
    public string? Xml { get; }

    /// <summary>Gets the relationships whose source is this part, written to the part's relationships part.</summary>
    public IList<OpcRelationship> Relationships => _relationships;

    /// <summary>Gets or sets how the part is declared in the content types.</summary>
    public OpcContentTypeRegistration Registration { get; set; }

    /// <summary>Gets or sets a content type written instead of <see cref="ContentType"/> in the content types (or in <c>pkg:contentType</c>), to build a wrong declaration.</summary>
    public string? DeclaredContentType { get; set; }

    /// <summary>Gets or sets whether the content type entry is written twice (a duplicate <c>Override</c> or <c>Default</c>). Not used by the flat format.</summary>
    public bool DuplicateContentTypeEntry { get; set; }

    /// <summary>Gets or sets whether the part is written twice (two ZIP items with one name, or two <c>pkg:part</c> elements).</summary>
    public bool DuplicatePart { get; set; }

    /// <summary>Gets or sets whether the part itself is left out of the package while its content type entry and the relationships that target it remain, which dangles them.</summary>
    public bool OmitPartItem { get; set; }

    /// <summary>Gets or sets whether the relationships part of this part is left out although <see cref="Relationships"/> has entries.</summary>
    public bool OmitRelationshipsPart { get; set; }

    /// <summary>Gets or sets the ZIP item name (or <c>pkg:name</c>) written verbatim instead of the one derived from <see cref="PartName"/>, for example a different case, a backslash or a missing slash.</summary>
    public string? ItemNameOverride { get; set; }

    /// <summary>Gets or sets the ZIP item name (or <c>pkg:name</c>) of the relationships part written verbatim instead of <c>{dir}/_rels/{file}.rels</c>, to misplace it.</summary>
    public string? RelationshipsItemNameOverride { get; set; }

    /// <summary>Gets the options that only apply to flat OPC.</summary>
    public FlatPartOptions Flat { get; } = new();

    /// <summary>Returns the name of the relationships part of a part: <c>{dir}/_rels/{file}.rels</c> (ECMA-376 Part 2, 9.3.3).</summary>
    /// <param name="partName">The part name with a leading slash.</param>
    /// <returns>The relationships part name with a leading slash.</returns>
    public static string GetRelationshipsPartName(string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);
        int slash = partName.LastIndexOf('/');
        return string.Concat(partName.AsSpan(0, slash + 1), "_rels/", partName.AsSpan(slash + 1), ".rels");
    }

    /// <summary>Returns the extension of a part name without the dot, or throws when there is none.</summary>
    /// <param name="partName">The part name.</param>
    /// <returns>The extension.</returns>
    public static string GetExtension(string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);
        string segment = partName[(partName.LastIndexOf('/') + 1)..];
        int dot = segment.LastIndexOf('.');
        return dot < 0
            ? throw new InvalidOperationException($"The part name '{partName}' has no extension for a Default registration.")
            : segment[(dot + 1)..];
    }

    /// <summary>Adds a relationship whose source is this part.</summary>
    /// <param name="type">The relationship type.</param>
    /// <param name="target">The Target attribute.</param>
    /// <param name="targetMode">The target mode.</param>
    /// <param name="id">The Id; <see langword="null"/> assigns <c>rId</c> and the position.</param>
    /// <returns>This part.</returns>
    public OpcPart AddRelationship(string type, string target, OpcTargetMode targetMode = OpcTargetMode.Internal, string? id = null)
    {
        _relationships.Add(new OpcRelationship(type, target) { Id = id, TargetMode = targetMode });
        return this;
    }
}

/// <summary>One item of a package after parts, relationships parts and switches are resolved; used by the OPC writers.</summary>
internal sealed class OpcItem
{
    public required string PartName { get; init; }

    public string? NameOverride { get; init; }

    public string? ContentType { get; init; }

    public OpcContentTypeRegistration Registration { get; init; }

    public bool DuplicateContentTypeEntry { get; init; }

    public bool DuplicatePart { get; init; }

    public bool Omitted { get; init; }

    public required byte[] Data { get; init; }

    public string? Text { get; init; }

    public required FlatPartOptions Flat { get; init; }
}

/// <summary>XML writing helpers shared by the package builders: UTF-8 without a byte order mark, deterministic text, no BCL surprises.</summary>
internal static class PackageXml
{
    internal static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Writes <paramref name="declaration"/> literally, then the fragment <paramref name="body"/> produces.</summary>
    internal static byte[] Write(string declaration, Action<XmlWriter> body)
    {
        using MemoryStream stream = new();
        stream.Write(Utf8.GetBytes(declaration));
        XmlWriterSettings settings = new()
        {
            Encoding = Utf8,
            OmitXmlDeclaration = true,
            ConformanceLevel = ConformanceLevel.Fragment,
            NewLineChars = "\n",
            Indent = false,
            CloseOutput = false,
        };
        using (var writer = XmlWriter.Create(stream, settings))
        {
            body(writer);
        }

        return stream.ToArray();
    }
}

/// <summary>
/// Common model of the OPC builders: parts, relationships and the switches that apply to both the ZIP form
/// (<see cref="OpcBuilder"/>) and the flat XML form (<see cref="FlatOpcBuilder"/>). Both write literal structures
/// with <c>System.Xml</c> and never use a PowerSharp writer or <c>System.IO.Packaging</c> (FR-TST-320, FR-TST-324).
/// </summary>
/// <typeparam name="TSelf">The concrete builder, for fluent calls.</typeparam>
public abstract class OpcPackageBuilder<TSelf>
    where TSelf : OpcPackageBuilder<TSelf>
{
    /// <summary>The relationships namespace (ECMA-376 Part 2, 9.3).</summary>
    public const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The standard content type of a relationships part (ECMA-376 Part 2, 10.1.2.2.4).</summary>
    public const string RelationshipsContentTypeValue = "application/vnd.openxmlformats-package.relationships+xml";

    internal const string XmlDeclaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";

    private readonly List<OpcPart> _parts = [];
    private readonly List<OpcRelationship> _packageRelationships = [];

    internal OpcPackageBuilder()
    {
    }

    /// <summary>Gets the parts, in the order they are written.</summary>
    public IList<OpcPart> Parts => _parts;

    /// <summary>Gets the relationships whose source is the package itself, written to <c>/_rels/.rels</c>.</summary>
    public IList<OpcRelationship> PackageRelationships => _packageRelationships;

    /// <summary>Gets or sets whether the package relationships part is left out.</summary>
    public bool OmitPackageRelationships { get; set; }

    /// <summary>Gets or sets the ZIP item name (or <c>pkg:name</c>) of the package relationships part, written verbatim, to misplace it.</summary>
    public string? PackageRelationshipsNameOverride { get; set; }

    /// <summary>
    /// Gets or sets the content type of every relationships part; <see cref="RelationshipsContentTypeValue"/> by default.
    /// <see langword="null"/> declares none (no <c>Default</c> entry for <c>rels</c>, no <c>pkg:contentType</c> on relationships parts),
    /// any other value declares a wrong type.
    /// </summary>
    public string? RelationshipsContentType { get; set; } = RelationshipsContentTypeValue;

    private TSelf Self => (TSelf)this;

    /// <summary>Adds a part.</summary>
    /// <param name="part">The part; keep a reference to set its switches or relationships before building.</param>
    /// <returns>This builder.</returns>
    public TSelf AddPart(OpcPart part)
    {
        _parts.Add(part ?? throw new ArgumentNullException(nameof(part)));
        return Self;
    }

    /// <summary>Adds an XML part from literal text.</summary>
    /// <param name="partName">The part name with a leading slash.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="xml">The XML text.</param>
    /// <returns>This builder.</returns>
    public TSelf AddPart(string partName, string contentType, string xml)
    {
        return AddPart(new OpcPart(partName, contentType, xml));
    }

    /// <summary>Adds a part from bytes.</summary>
    /// <param name="partName">The part name with a leading slash.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="data">The content.</param>
    /// <returns>This builder.</returns>
    public TSelf AddPart(string partName, string contentType, byte[] data)
    {
        return AddPart(new OpcPart(partName, contentType, data));
    }

    /// <summary>Adds a relationship whose source is the package.</summary>
    /// <param name="type">The relationship type.</param>
    /// <param name="target">The Target attribute.</param>
    /// <param name="targetMode">The target mode.</param>
    /// <param name="id">The Id; <see langword="null"/> assigns <c>rId</c> and the position.</param>
    /// <returns>This builder.</returns>
    public TSelf AddPackageRelationship(string type, string target, OpcTargetMode targetMode = OpcTargetMode.Internal, string? id = null)
    {
        _packageRelationships.Add(new OpcRelationship(type, target) { Id = id, TargetMode = targetMode });
        return Self;
    }

    internal List<OpcItem> CollectItems()
    {
        List<OpcItem> items = [RelationshipsItem("/_rels/.rels", _packageRelationships, OmitPackageRelationships, PackageRelationshipsNameOverride)];
        foreach (OpcPart part in _parts)
        {
            items.Add(new OpcItem
            {
                PartName = part.PartName,
                NameOverride = part.ItemNameOverride,
                ContentType = part.DeclaredContentType ?? part.ContentType,
                Registration = part.Registration,
                DuplicateContentTypeEntry = part.DuplicateContentTypeEntry,
                DuplicatePart = part.DuplicatePart,
                Omitted = part.OmitPartItem,
                Data = part.Data,
                Text = part.Xml,
                Flat = part.Flat,
            });
            if (part.Relationships.Count > 0)
            {
                items.Add(RelationshipsItem(
                    OpcPart.GetRelationshipsPartName(part.PartName),
                    part.Relationships,
                    part.OmitRelationshipsPart,
                    part.RelationshipsItemNameOverride));
            }
        }

        return items;
    }

    private static byte[] BuildRelationshipsXml(IList<OpcRelationship> relationships)
    {
        return PackageXml.Write(XmlDeclaration, writer =>
        {
            writer.WriteStartElement("Relationships", RelationshipsNamespace);
            for (int i = 0; i < relationships.Count; i++)
            {
                OpcRelationship relationship = relationships[i];
                writer.WriteStartElement("Relationship", RelationshipsNamespace);
                if (!relationship.OmitId)
                {
                    writer.WriteAttributeString("Id", relationship.Id ?? "rId" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                if (!relationship.OmitType)
                {
                    writer.WriteAttributeString("Type", relationship.Type);
                }

                if (!relationship.OmitTarget)
                {
                    writer.WriteAttributeString("Target", relationship.Target);
                }

                if (relationship.TargetModeText is not null)
                {
                    writer.WriteAttributeString("TargetMode", relationship.TargetModeText);
                }
                else if (relationship.TargetMode == OpcTargetMode.External)
                {
                    writer.WriteAttributeString("TargetMode", "External");
                }

                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        });
    }

    private OpcItem RelationshipsItem(string partName, IList<OpcRelationship> relationships, bool omitted, string? nameOverride)
    {
        byte[] data = BuildRelationshipsXml(relationships);
        return new OpcItem
        {
            PartName = partName,
            NameOverride = nameOverride,
            ContentType = RelationshipsContentType,
            Registration = RelationshipsContentType is null ? OpcContentTypeRegistration.None : OpcContentTypeRegistration.Default,
            Omitted = omitted,
            Data = data,
            Text = PackageXml.Utf8.GetString(data),
            Flat = new FlatPartOptions(),
        };
    }
}

/// <summary>
/// Builds OPC packages (ECMA-376 Part 2, 2021 edition) byte by byte on top of <see cref="ZipBuilder"/>: parts from literal XML
/// strings and bytes, <c>[Content_Types].xml</c> with <c>Default</c> and <c>Override</c> entries, <c>/_rels/.rels</c> and
/// per-part relationships parts, independently of any PowerSharp writer and of <c>System.IO.Packaging</c> (FR-TST-320).
/// Defaults produce a valid package; every property, <see cref="OpcPart"/> switch and <see cref="OpcRelationship"/>
/// property omits or corrupts exactly one structural element. Output is deterministic: items are Stored, timestamps are
/// 1980-01-01 and the order is fixed (<c>[Content_Types].xml</c>, <c>_rels/.rels</c>, then each part followed by its relationships part).
/// </summary>
public sealed class OpcBuilder : OpcPackageBuilder<OpcBuilder>
{
    /// <summary>The content types namespace (ECMA-376 Part 2, 10.1.2).</summary>
    public const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private readonly List<OpcContentTypeEntry> _extraContentTypeEntries = [];

    /// <summary>Gets or sets the ZIP item name of the content types stream (default <c>[Content_Types].xml</c>); another value, for example a different case, builds a package without a valid one.</summary>
    public string ContentTypesItemName { get; set; } = "[Content_Types].xml";

    /// <summary>Gets or sets whether the content types stream is left out.</summary>
    public bool OmitContentTypes { get; set; }

    /// <summary>Gets or sets whether the content types stream is written after all parts instead of first.</summary>
    public bool ContentTypesLast { get; set; }

    /// <summary>Gets or sets the namespace of the content types root; <see cref="ContentTypesNamespace"/> by default.</summary>
    public string ContentTypesNamespaceOverride { get; set; } = ContentTypesNamespace;

    /// <summary>Gets entries written verbatim after the generated ones: duplicate or conflicting <c>Default</c> and <c>Override</c> elements, entries for parts that do not exist, and <c>Default</c> entries for extensions that carry no <see cref="OpcContentTypeRegistration.Default"/> part.</summary>
    public IList<OpcContentTypeEntry> ExtraContentTypeEntries => _extraContentTypeEntries;

    /// <summary>Gets or sets an action that changes the ZIP archive spec after all items are added (prefix, comment, central directory order and so on).</summary>
    public Action<ZipBuilder>? ConfigureZip { get; set; }

    /// <summary>Gets or sets an action that changes each ZIP entry spec before it is added (method, flags, extra fields); tell entries apart by <see cref="ZipEntrySpec.NameBytes"/>.</summary>
    public Action<ZipEntrySpec>? ConfigureEntry { get; set; }

    /// <summary>Builds the ZIP spec, so a test can patch it further before writing the bytes.</summary>
    /// <returns>The configured <see cref="ZipBuilder"/>.</returns>
    public ZipBuilder ToZipBuilder()
    {
        List<OpcItem> items = CollectItems();
        ZipBuilder zip = new();
        if (!OmitContentTypes && !ContentTypesLast)
        {
            AddEntry(zip, new ZipEntrySpec(ContentTypesItemName, BuildContentTypes(items)));
        }

        foreach (OpcItem item in items)
        {
            if (item.Omitted)
            {
                continue;
            }

            string name = item.NameOverride ?? (item.PartName.StartsWith('/') ? item.PartName[1..] : item.PartName);
            AddEntry(zip, new ZipEntrySpec(name, item.Data));
            if (item.DuplicatePart)
            {
                AddEntry(zip, new ZipEntrySpec(name, item.Data));
            }
        }

        if (!OmitContentTypes && ContentTypesLast)
        {
            AddEntry(zip, new ZipEntrySpec(ContentTypesItemName, BuildContentTypes(items)));
        }

        ConfigureZip?.Invoke(zip);
        return zip;
    }

    /// <summary>Builds the package.</summary>
    /// <returns>The bytes of the ZIP archive.</returns>
    public byte[] Build()
    {
        return ToZipBuilder().Build();
    }

    /// <summary>Builds the package and reports the offsets of its ZIP structures.</summary>
    /// <returns>The bytes and the layout.</returns>
    public ZipLayout BuildLayout()
    {
        return ToZipBuilder().BuildLayout();
    }

    private void AddEntry(ZipBuilder zip, ZipEntrySpec entry)
    {
        ConfigureEntry?.Invoke(entry);
        zip.Add(entry);
    }

    private byte[] BuildContentTypes(List<OpcItem> items)
    {
        List<OpcContentTypeEntry> defaults = [];
        List<OpcContentTypeEntry> overrides = [];
        foreach (OpcItem item in items)
        {
            if (item.Registration == OpcContentTypeRegistration.None || item.ContentType is null)
            {
                continue;
            }

            int copies = item.DuplicateContentTypeEntry ? 2 : 1;
            if (item.Registration == OpcContentTypeRegistration.Override)
            {
                for (int i = 0; i < copies; i++)
                {
                    overrides.Add(OpcContentTypeEntry.ForPart(item.PartName, item.ContentType));
                }

                continue;
            }

            string extension = OpcPart.GetExtension(item.PartName);
            OpcContentTypeEntry? existing = defaults.Concat(_extraContentTypeEntries).FirstOrDefault(e =>
                e.Kind == OpcContentTypeEntryKind.Default && string.Equals(e.Key, extension, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                for (int i = 0; i < copies; i++)
                {
                    defaults.Add(OpcContentTypeEntry.ForExtension(extension, item.ContentType));
                }
            }
            else if (!string.Equals(existing.ContentType, item.ContentType, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The Default entry for '{extension}' already has the content type '{existing.ContentType}'; use ExtraContentTypeEntries to build a conflict.");
            }
        }

        return PackageXml.Write(XmlDeclaration, writer =>
        {
            writer.WriteStartElement("Types", ContentTypesNamespaceOverride);
            foreach (OpcContentTypeEntry entry in defaults.Concat(overrides).Concat(_extraContentTypeEntries))
            {
                writer.WriteStartElement(entry.Kind == OpcContentTypeEntryKind.Default ? "Default" : "Override", ContentTypesNamespaceOverride);
                writer.WriteAttributeString(entry.Kind == OpcContentTypeEntryKind.Default ? "Extension" : "PartName", entry.Key);
                writer.WriteAttributeString("ContentType", entry.ContentType);
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        });
    }
}
