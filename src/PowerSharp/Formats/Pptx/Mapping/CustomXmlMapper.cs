// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// A part that the custom data mappers plan for a save, with the writer of its content (spec 07 section 4.11, spec 21 section 3.3): the entry that goes
/// into the candidates of <see cref="PartPlan.Build"/>, and the delegate that <c>IPptxPartContent.WritePart</c> calls for it.
/// </summary>
/// <param name="Entry">The part as the planner needs it.</param>
/// <param name="Write">Writes the whole content of the part into the stream, which stays open: the stream of the entry, the operation of the save and the conformance class that the part is written for.</param>
internal sealed record CustomDataPartContent(PartPlanEntry Entry, Action<Stream, OperationScope, OoxmlConformance> Write);

/// <summary>What a load remembers about one custom XML item, so that the save can keep the names and copy what did not change.</summary>
/// <param name="Item">The name of the item part in the source package.</param>
/// <param name="Properties">The name of the item-properties part that the item owns in the source package, or <see langword="null"/> when the item had none, or shared it with an earlier item.</param>
/// <param name="Blob">The blob of the item bytes as read.</param>
/// <param name="FileItemId">The <c>ds:itemID</c> as the properties part had it, or <see langword="null"/> when there was no usable properties part. The id of the part can differ from it: a duplicate was replaced (<c>PS0715</c>).</param>
/// <param name="SchemaReferences">The <c>ds:schemaRef@ds:uri</c> values as the properties part had them.</param>
/// <param name="Relationships">The relationships of the item part as read.</param>
internal sealed record LoadedCustomXml(
    PartName Item,
    PartName? Properties,
    BlobId Blob,
    Guid? FileItemId,
    ImmutableArray<string> SchemaReferences,
    ImmutableArray<Relationship> Relationships);

/// <summary>
/// The custom XML items that a load read (spec 07 section 4.11, FR-DOM-204): the parts by the name of their item part, which the customer data lists resolve
/// their <c>r:id</c> through, and the memory of the load that <see cref="CustomXmlMapper.Plan"/> reads.
/// </summary>
/// <remarks>The collection belongs to one load and one thread, like the presentation it describes.</remarks>
internal sealed class CustomXmlSources
{
    private readonly Dictionary<PartName, CustomXmlPart> _byItem = [];
    private readonly Dictionary<CustomXmlPart, LoadedCustomXml> _loaded = new(ReferenceEqualityComparer.Instance);
    private readonly List<CustomXmlPart> _parts = [];

    /// <summary>Gets the number of items that were read.</summary>
    public int Count => _parts.Count;

    /// <summary>Gets the parts in the order in which they were read.</summary>
    public IReadOnlyList<CustomXmlPart> Parts => _parts;

    /// <summary>Finds the part that was read from an item part.</summary>
    /// <param name="item">The name of the item part in the source package.</param>
    /// <param name="part">The part, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the item part was read as a custom XML item.</returns>
    public bool TryGetPart(PartName item, out CustomXmlPart? part)
    {
        return _byItem.TryGetValue(item, out part);
    }

    /// <summary>Finds what a part was read from.</summary>
    /// <param name="part">A part of the presentation.</param>
    /// <param name="loaded">What was read, or <see langword="null"/> for a part that was added after the load.</param>
    /// <returns><see langword="true"/> when the part was read from a file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public bool TryGetSource(CustomXmlPart part, out LoadedCustomXml? loaded)
    {
        ArgumentNullException.ThrowIfNull(part);
        return _loaded.TryGetValue(part, out loaded);
    }

    internal void Add(CustomXmlPart part, LoadedCustomXml loaded)
    {
        _byItem[loaded.Item] = part;
        _loaded[part] = loaded;
        _parts.Add(part);
    }
}

/// <summary>
/// The custom XML parts of a save: the candidate parts with their content writers, and the names that the owners relate to (spec 07 section 4.11, SR-DOM-010,
/// SR-DOM-070).
/// </summary>
internal sealed class CustomXmlPlan
{
    private readonly Dictionary<CustomXmlPart, PartName> _items;
    private readonly List<CustomXmlPart> _order;

    internal CustomXmlPlan(ImmutableArray<CustomDataPartContent> parts, Dictionary<CustomXmlPart, PartName> items, List<CustomXmlPart> order)
    {
        Parts = parts;
        _items = items;
        _order = order;
    }

    /// <summary>Gets the planned parts: for each custom XML part of the presentation, in order, its item part and its item-properties part.</summary>
    public ImmutableArray<CustomDataPartContent> Parts { get; }

    /// <summary>Gets the number of custom XML parts that are planned.</summary>
    public int Count => _order.Count;

    /// <summary>Finds the name of the item part of a custom XML part in the saved package.</summary>
    /// <param name="part">The part.</param>
    /// <param name="item">The name, or <c>default</c>.</param>
    /// <returns><see langword="true"/> when the part is planned.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public bool TryGetItemName(CustomXmlPart part, out PartName item)
    {
        ArgumentNullException.ThrowIfNull(part);
        return _items.TryGetValue(part, out item);
    }

    /// <summary>
    /// Relates an owner part to every custom XML item of the presentation (SR-PPTX-005): the presentation part holds a relationship to each item, whether its
    /// <c>p:custDataLst</c> refers to it or not, which is what keeps an item that no list refers to in the package. A relationship that exists keeps its identifier;
    /// a new one gets the next free one and is appended.
    /// </summary>
    /// <param name="owner">The name of the owner part in the saved package, normally the presentation part.</param>
    /// <param name="relationships">The relationships of the owner as planned so far.</param>
    /// <returns>The relationships with one custom XML relationship to every planned item.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public ImmutableArray<Relationship> RelateAll(PartName owner, ImmutableArray<Relationship> relationships)
    {
        ImmutableArray<Relationship> result = relationships;
        foreach (CustomXmlPart part in _order)
        {
            result = CustomerDataMapper.EnsureRelationship(result, CustomXmlMapper.ItemRelationshipType, owner, _items[part], out _);
        }

        return result;
    }
}

/// <summary>
/// Maps the custom XML parts of a package to <see cref="CustomXmlPart"/> and back (spec 07 section 4.11, FR-DOM-200 to FR-DOM-207, SR-DOM-070; spec 21
/// section 5.2; ECMA-376 Part 1 section 22.5): the item part <c>customXml/itemN.xml</c> with the document, and the properties part
/// <c>customXml/itemPropsN.xml</c> (<c>ds:datastoreItem</c>) with the item ID and the schema references.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> takes every dispatched part of the kind <see cref="PartKind.CustomXmlItem"/> in the order of the part graph. The bytes of the item
/// go into the blob store exactly as the package holds them (encoding, byte order mark and declaration included) and are not parsed: the part reads them again only when
/// <see cref="CustomXmlPart.Data"/>, <see cref="CustomXmlPart.GetXml"/> or <see cref="CustomXmlPart.RootElement"/> is used (FR-DOM-207). The item ID and the schema
/// references come from the properties part that the item relates to with <c>customXmlProps</c>; an item without one, or whose one cannot be read, gets a deterministic ID
/// of the presentation (FR-DOM-202), and an ID that an earlier item has is replaced the same way (<c>PS0715</c>).
/// </para>
/// <para>
/// <b>Malformed items.</b> An item that is not well-formed, has a document type declaration or has a character that XML 1.0 forbids is kept as the bytes it is and
/// reported with <c>PS0715</c>, once for each damaged item. The check reads the stored blob once with a scanning reader that keeps nothing, so the load holds no copy of the
/// item; it does not stop the load, and it fails only when a limit of the load does (<c>PS0511</c>).
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Plan"/> plans an item part and a properties part for each custom XML part of the presentation. The item is written from the blob store,
/// byte for byte; the properties part is written from <see cref="CustomXmlPart.ItemId"/> and <see cref="CustomXmlPart.SchemaReferences"/>
/// (<c>ds:itemID="{GUID}"</c> and one <c>ds:schemaRef</c> for each URI, in order). A part that was read keeps its names and is copied from the source while it is as it was
/// read; the planner decides that from <see cref="PlannedPart.Source"/> and <see cref="PlannedPart.ContentChanged"/>. The owners relate to the items through
/// <see cref="CustomXmlPlan.RelateAll"/> and <see cref="CustomerDataMapper.Plan"/>.
/// </para>
/// </remarks>
internal static class CustomXmlMapper
{
    /// <summary>The namespace of <c>ds:datastoreItem</c> (ECMA-376 Part 1 section 22.5.2.1).</summary>
    internal const string DatastoreNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/customXml";

    private const string DatastoreItemName = "datastoreItem";
    private const string SchemaRefsName = "schemaRefs";
    private const string SchemaRefName = "schemaRef";
    private const string ItemIdAttribute = "itemID";
    private const string UriAttribute = "uri";
    private const string DatastorePrefix = "ds";
    private const string MalformedKey = "customXmlRepaired";

    private static readonly PptxAttributeOrder s_itemOrder = new("ds:itemID");
    private static readonly PptxAttributeOrder s_refOrder = new("ds:uri");

    /// <summary>Gets the relationship type from an owner to a custom XML item (<c>odr:customXml</c>), in the Transitional vocabulary.</summary>
    internal static string ItemRelationshipType { get; } = PptxPartTable.Get(PartKind.CustomXmlItem).RelationshipTypes[0];

    /// <summary>Gets the relationship type from an item to its properties part (<c>odr:customXmlProps</c>), in the Transitional vocabulary.</summary>
    internal static string PropertiesRelationshipType { get; } = PptxPartTable.Get(PartKind.CustomXmlProperties).RelationshipTypes[0];

    /// <summary>
    /// Reads the custom XML items of a package into <see cref="Presentation.CustomXmlParts"/> (FR-DOM-204, FR-DOM-207, SR-DOM-070).
    /// </summary>
    /// <param name="context">The read context of the load; its limits become the limits of the collection.</param>
    /// <param name="parts">The dispatched parts of the package in the order of the part graph; parts of other kinds are ignored.</param>
    /// <param name="presentation">The presentation that is being loaded, which owns the blob store and the collection.</param>
    /// <param name="tracker">The tracker of the source parts, or <see langword="null"/>: a part is registered with its item part, so that an edit marks that part and not the main part.</param>
    /// <returns>What was read, which the customer data readers and <see cref="Plan"/> use.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="parts"/> or <paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">There are more items than <c>MaxCustomXmlParts</c>, or an item is longer than <c>MaxCustomXmlPartBytes</c> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static CustomXmlSources Read(PptxReadContext context, IEnumerable<DispatchedPart> parts, Presentation presentation, SourcePartTracker? tracker = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(presentation);
        CustomXmlPartCollection collection = presentation.CustomXmlParts;
        collection.Limits = context.Scope.Limits;
        var sources = new CustomXmlSources();
        var claimedProperties = new HashSet<PartName>();
        foreach (DispatchedPart dispatched in parts)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            if (dispatched.Kind != PartKind.CustomXmlItem)
            {
                continue;
            }

            ReadItem(context, dispatched.Node, presentation, collection, sources, claimedProperties, tracker);
        }

        return sources;
    }

    /// <summary>
    /// Plans the custom XML parts of a save: an item part and a properties part for every part of <see cref="Presentation.CustomXmlParts"/>, in order (SR-DOM-070).
    /// </summary>
    /// <param name="presentation">The presentation that is saved.</param>
    /// <param name="names">The names of the save; the loaded names are reserved in it already. New parts take the next free <c>customXml/item{n}.xml</c> and <c>customXml/itemProps{n}.xml</c>.</param>
    /// <param name="sources">What the load read, or <see langword="null"/> for a presentation that was not loaded from a package.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    public static CustomXmlPlan Plan(Presentation presentation, PartNameAllocator names, CustomXmlSources? sources)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(names);
        var order = new List<CustomXmlPart>(presentation.CustomXmlParts.Count);
        foreach (CustomXmlPart part in presentation.CustomXmlParts)
        {
            order.Add(part);
            if (sources is not null && sources.TryGetSource(part, out LoadedCustomXml? loaded) && loaded is not null)
            {
                // The names the parts keep are taken before new ones are numbered, so that a new part never takes the number of a part that comes later.
                _ = names.Reserve(loaded.Item);
                if (loaded.Properties is { } properties)
                {
                    _ = names.Reserve(properties);
                }
            }
        }

        var items = new Dictionary<CustomXmlPart, PartName>(order.Count, ReferenceEqualityComparer.Instance);
        ImmutableArray<CustomDataPartContent>.Builder planned = ImmutableArray.CreateBuilder<CustomDataPartContent>(order.Count * 2);
        BlobStore store = presentation.Blobs;
        foreach (CustomXmlPart part in order)
        {
            LoadedCustomXml? loaded = null;
            _ = sources?.TryGetSource(part, out loaded);
            PartName itemName = loaded?.Item ?? names.Allocate(PartKind.CustomXmlItem);
            PartName propertiesName = loaded?.Properties ?? names.Allocate(PartKind.CustomXmlProperties);
            items.Add(part, itemName);

            ImmutableArray<Relationship> relationships = loaded is { Relationships.IsDefault: false } ? loaded.Relationships : [];
            relationships = DropOtherProperties(relationships, propertiesName);
            relationships = CustomerDataMapper.EnsureRelationship(relationships, PropertiesRelationshipType, itemName, propertiesName, out _);

            var item = new PlannedPart(itemName, PptxPartTable.Get(PartKind.CustomXmlItem).WriteContentType!, relationships)
            {
                Source = loaded?.Item,
                ContentChanged = loaded is null || !part.Blob.Equals(loaded.Blob),
            };
            BlobId blob = part.Blob;
            planned.Add(new CustomDataPartContent(new PartPlanEntry(item, PartKind.CustomXmlItem), (output, _, _) => CopyBlob(store, blob, output)));

            var properties = new PlannedPart(propertiesName, PptxPartTable.Get(PartKind.CustomXmlProperties).WriteContentType!, [])
            {
                Source = loaded?.Properties,
                ContentChanged = loaded is null || !PropertiesAsRead(part, loaded),
            };
            Guid itemId = part.ItemId;
            ImmutableArray<string> references = [.. part.SchemaReferences];
            string propertiesPartName = propertiesName.Value;
            planned.Add(new CustomDataPartContent(
                new PartPlanEntry(properties, PartKind.CustomXmlProperties),
                (output, scope, conformance) => WriteProperties(itemId, references, output, scope, propertiesPartName, conformance)));
        }

        return new CustomXmlPlan(planned.MoveToImmutable(), items, order);
    }

    /// <summary>
    /// Writes a properties part: <c>ds:datastoreItem</c> with <c>ds:itemID</c> and a <c>ds:schemaRefs</c> that lists the schema URIs in order (SR-DOM-070).
    /// </summary>
    /// <param name="itemId">The item ID, written as an uppercase GUID in braces.</param>
    /// <param name="schemaReferences">The schema URIs.</param>
    /// <param name="output">The stream of the part; it stays open.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part, for diagnostics.</param>
    /// <param name="conformance">The conformance class of the save; not <see cref="OoxmlConformance.AsLoaded"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public static void WriteProperties(
        Guid itemId,
        ImmutableArray<string> schemaReferences,
        Stream output,
        OperationScope scope,
        string partName,
        OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        writer.StartRoot(DatastoreItemName, new NamespaceOrder(DatastorePrefix, DatastoreNamespace), s_itemOrder);
        writer.WriteGuid("ds:itemID", itemId);
        writer.StartElement(DatastorePrefix, SchemaRefsName);
        if (!schemaReferences.IsDefaultOrEmpty)
        {
            foreach (string uri in schemaReferences)
            {
                writer.StartElement(DatastorePrefix, SchemaRefName, s_refOrder);
                writer.WriteAttribute("ds:uri", TagsMapper.EscapeUnrepresentable(uri));
                writer.EndElement();
            }
        }

        writer.EndElement();
        writer.EndElement();
        writer.Complete();
    }

    private static void ReadItem(
        PptxReadContext context,
        PartGraphNode node,
        Presentation presentation,
        CustomXmlPartCollection collection,
        CustomXmlSources sources,
        HashSet<PartName> claimedProperties,
        SourcePartTracker? tracker)
    {
        OperationScope scope = context.Scope;
        OpcPart item = node.Part;
        if (item.Length is { } declared)
        {
            collection.ThrowIfTooLong(declared);
        }

        BlobId blob;
        using (Stream content = item.OpenRead())
        {
            blob = presentation.Blobs.Add(content, scope.Cancellation);
        }

        PropertiesRead properties = ReadProperties(context, node, claimedProperties);
        CustomXmlPart part = collection.AddLoaded(
            blob,
            properties.ItemId,
            properties.SchemaReferences.IsDefault ? null : properties.SchemaReferences,
            scope.Diagnostics);
        if (!IsWellFormed(presentation.Blobs, blob, scope))
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.CustomXmlRepaired, new DiagnosticLocation(PartName: item.Name.Value), default, MalformedKey);
        }

        sources.Add(
            part,
            new LoadedCustomXml(
                item.Name,
                properties.Name,
                blob,
                properties.ItemId,
                properties.SchemaReferences.IsDefault ? [] : properties.SchemaReferences,
                [.. item.Relationships]));
        if (tracker is not null && tracker.TryGetPart(item.Name, out _))
        {
            tracker.Register(part, item.Name);
        }
    }

    // The item-properties part that the item relates to. An item without one, or whose one is not a properties part, has no ID of its file; a part that an earlier item owns
    // is read for its ID, so that the repeat is found, but belongs to the earlier item.
    private static PropertiesRead ReadProperties(PptxReadContext context, PartGraphNode node, HashSet<PartName> claimedProperties)
    {
        foreach (PartGraphEdge edge in node.Outgoing)
        {
            if (!PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? row) || row.Kind != PartKind.CustomXmlProperties)
            {
                continue;
            }

            OpcPart part = edge.Target.Part;
            bool owned = claimedProperties.Add(part.Name);
            PropertiesRead read = ReadPropertiesPart(context, part);
            return owned ? read with { Name = part.Name } : read with { Name = null };
        }

        return default;
    }

    private static PropertiesRead ReadPropertiesPart(PptxReadContext context, OpcPart part)
    {
        Guid? itemId = null;
        ImmutableArray<string>.Builder references = ImmutableArray.CreateBuilder<string>();
        try
        {
            using PptxPartReader reader = context.OpenPart(part);
            if (reader.MoveToContent() != XmlNodeType.Element || !IsDatastoreName(reader, DatastoreItemName))
            {
                reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
                return default;
            }

            string? text = reader.GetAttribute(ItemIdAttribute, DatastoreNamespace) ?? reader.GetAttribute(ItemIdAttribute);
            if (new PptxValueReader(context, reader).TryParseGuid(text, ItemIdAttribute, out Guid id, required: true, isAttribute: true))
            {
                itemId = id;
            }

            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && IsDatastoreName(reader, SchemaRefName)
                    && (reader.GetAttribute(UriAttribute, DatastoreNamespace) ?? reader.GetAttribute(UriAttribute)) is { } uri)
                {
                    references.Add(uri);
                }
            }
        }
        catch (XmlException exception)
        {
            int? line = exception.LineNumber > 0 ? exception.LineNumber : null;
            int? column = line is not null && exception.LinePosition > 0 ? exception.LinePosition : null;
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.PartUnreadable, new DiagnosticLocation(PartName: part.Name.Value, Line: line, Column: column));

            // Nothing of a part that cannot be read is trusted; the properties are written afresh.
            return default;
        }

        return new PropertiesRead(null, itemId, references.ToImmutable());
    }

    private static bool IsDatastoreName(PptxPartReader reader, string localName)
    {
        return string.Equals(reader.NamespaceURI, DatastoreNamespace, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);
    }

    // A reader that keeps nothing: the stored bytes are read once through the secure settings, and the result is only whether they are one well-formed document. A reader of its
    // own scope keeps a damaged item from putting an error into the diagnostics of the load; the limits and the cancellation are those of the load.
    private static bool IsWellFormed(BlobStore store, BlobId blob, OperationScope loadScope)
    {
        var options = new SafeXmlReaderOptions(XmlDtdPolicy.Prohibit, RecoverInvalidCharacters: false) { ReportNonUtfEncoding = false };
        using var scope = new OperationScope(loadScope.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: loadScope.Cancellation);
        try
        {
            using Stream stream = store.Get(blob).OpenRead();
            using XmlReader reader = SafeXml.CreateReader(stream, options, scope);
            bool root = false;
            while (reader.Read())
            {
                root |= reader.NodeType == XmlNodeType.Element;
            }

            scope.Complete();
            return root;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            return false;
        }
    }

    private static void CopyBlob(BlobStore store, BlobId blob, Stream output)
    {
        using Stream input = store.Get(blob).OpenRead();
        input.CopyTo(output);
    }

    // The relationships of an item that name another properties part than the planned one are not kept: one item has one properties part.
    private static ImmutableArray<Relationship> DropOtherProperties(ImmutableArray<Relationship> relationships, PartName properties)
    {
        ImmutableArray<Relationship>.Builder kept = ImmutableArray.CreateBuilder<Relationship>(relationships.Length);
        foreach (Relationship relationship in relationships)
        {
            bool isProperties = string.Equals(relationship.Type, PropertiesRelationshipType, StringComparison.Ordinal);
            if (!isProperties || relationship.ResolvedTarget == properties)
            {
                kept.Add(relationship);
            }
        }

        return kept.Count == relationships.Length ? relationships : kept.ToImmutable();
    }

    private static bool PropertiesAsRead(CustomXmlPart part, LoadedCustomXml loaded)
    {
        if (loaded.FileItemId is not { } fileId || loaded.Properties is null || part.ItemId != fileId)
        {
            return false;
        }

        if (part.SchemaReferences.Count != loaded.SchemaReferences.Length)
        {
            return false;
        }

        for (int i = 0; i < loaded.SchemaReferences.Length; i++)
        {
            if (!string.Equals(part.SchemaReferences[i], loaded.SchemaReferences[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // What the properties part gave: the part that the item owns, its item ID and its schema references; default for an item without a usable properties part.
    private readonly record struct PropertiesRead(PartName? Name, Guid? ItemId, ImmutableArray<string> SchemaReferences);
}
