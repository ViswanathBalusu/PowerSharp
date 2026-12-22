// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// What the reader of a part needs to resolve the <c>r:id</c> of a customer data list: the part graph node that holds the relationships, and what the load read of
/// the custom XML items and of the tags (spec 07 section 4.11).
/// </summary>
/// <param name="Owner">The node of the part that contains the list: the presentation part, or the slide, layout, master or notes part that holds the page or the shape.</param>
/// <param name="CustomXml">The custom XML items that <see cref="CustomXmlMapper.Read"/> read.</param>
/// <param name="Tags">The memory of the load for the tags parts, which the reader fills in as it reads them.</param>
internal sealed record CustomerDataReadScope(PartGraphNode Owner, CustomXmlSources CustomXml, TagsSources Tags);

/// <summary>
/// The relationship identifiers that a <c>p:custDataLst</c> is written with (SR-DOM-010): one for each custom XML part the owner refers to, in order, and the one of its tags part.
/// </summary>
/// <param name="CustomXmlIds">The identifiers of the <c>customXml</c> relationships, in the order of <see cref="CustomData.Parts"/>.</param>
/// <param name="TagsId">The identifier of the <c>tags</c> relationship, or <see langword="null"/> when the owner has no tags.</param>
internal sealed record CustomerDataLinks(ImmutableArray<string> CustomXmlIds, string? TagsId);

/// <summary>
/// The customer data of one owner, planned for a save (SR-DOM-010, SR-DOM-072).
/// </summary>
/// <param name="Relationships">The relationships of the owner part with the ones that the list needs added; the identifiers of the existing ones are kept.</param>
/// <param name="Parts">The parts that the list brings along: the tags part when the owner has tags. The custom XML parts are planned once for the package, by <see cref="CustomXmlMapper.Plan"/>.</param>
/// <param name="Links">What <see cref="CustomerDataMapper.Write(PptxXmlWriter, CustomerDataPlan)"/> writes, or <see langword="null"/> when the owner has no customer data and nothing is written (SR-DOM-072).</param>
internal sealed record CustomerDataPlan(ImmutableArray<Relationship> Relationships, ImmutableArray<CustomDataPartContent> Parts, CustomerDataLinks? Links)
{
    /// <summary>Gets a value indicating whether a <c>p:custDataLst</c> is written.</summary>
    public bool HasContent => Links is not null;
}

/// <summary>
/// Maps <c>p:custDataLst</c> to <see cref="CustomData"/> and back (spec 07 section 4.11, FR-DOM-203, FR-DOM-206, SR-DOM-010, SR-DOM-072; ECMA-376 Part 1 section
/// 19.2.1.9): a list of <c>p:custData@r:id</c> entries, each a relationship to a custom XML item, followed by at most one <c>p:tags@r:id</c>, the relationship to the tags part.
/// </summary>
/// <remarks>
/// <para>
/// <b>Owners.</b> The list has the same shape wherever it stands: child of <c>p:presentation</c>, of <c>p:cSld</c> of every page kind, and of the <c>p:nvPr</c> of a shape. One
/// <see cref="Read"/> and one <see cref="Write(PptxXmlWriter, CustomerDataPlan)"/> serve all three: the reader of the page, and the reader of <c>p:nvPr</c> that chapter 09
/// adds, call them on the element and pass the <see cref="CustomData"/> of the owner. The element hand-off table of spec 21 section 6.2 cannot take these as its delegates
/// for <c>p:cSld/p:custDataLst</c>, because its signature carries neither the relationships of the part nor what the load read; the reader of the page calls them from where it has both.
/// </para>
/// <para>
/// <b>Reading.</b> The <c>r:id</c> of an entry is resolved through the relationships of the part that holds the list. A <c>p:custData</c> must lead to an item that
/// <see cref="CustomXmlMapper.Read"/> read, and the part is added to <see cref="CustomData.Parts"/> in file order; a <c>p:tags</c> must lead to a tags part, whose tags go to
/// <see cref="CustomData.Tags"/> (<see cref="TagsMapper.Read"/>). An entry with no <c>r:id</c>, with an identifier that no relationship has, or whose relationship leads to something
/// else is dropped and reported with <c>PS2104</c> (or <c>PS2102</c> when the relationship leads to a part of another kind); one whose relationship the part graph dropped already (<c>PS2104</c>, <c>PS2107</c>) or that is external is dropped without a
/// second report. A second <c>p:tags</c> is ignored: the schema allows one. Other children are ignored.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Plan"/> gives each part the owner refers to a <c>customXml</c> relationship and the tags part a <c>tags</c> relationship, in the relationships of the
/// owner part: one that exists to the same target keeps its identifier, and a new one is appended with the next free identifier. <see cref="Write(PptxXmlWriter, CustomerDataPlan)"/>
/// then writes the list. Customer data with no parts and no tags plans and writes nothing. The part of the page or presentation that holds the list is written in the schema
/// order of its parent (<c>p:custDataLst</c> follows <c>p:photoAlbum</c> in <c>p:presentation</c> and <c>p:spTree</c> in <c>p:cSld</c>); that order belongs to the writer of the parent.
/// </para>
/// </remarks>
internal static class CustomerDataMapper
{
    private const string CustDataListName = "custDataLst";
    private const string CustDataName = "custData";
    private const string TagsName = "tags";
    private const string IdAttribute = "id";

    private static readonly PptxAttributeOrder s_idOrder = new("r:id");

    /// <summary>Gets the relationship type from an owner to its tags part (<c>odr:tags</c>), in the Transitional vocabulary.</summary>
    internal static string TagsRelationshipType { get; } = PptxPartTable.Get(PartKind.Tags).RelationshipTypes[0];

    /// <summary>
    /// Reads a <c>p:custDataLst</c> into the customer data of its owner (SR-DOM-010, FR-DOM-203).
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>p:custDataLst</c>. On return it is on the end tag, or on the start tag when the element is empty.</param>
    /// <param name="scope">What resolves the relationship identifiers of the list.</param>
    /// <param name="target">The customer data of the owner, which the parts and the tags are added to.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on a <c>p:custDataLst</c> element.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tags part holds more tags than the limit allows (PS0511).</exception>
    public static void Read(PptxReadContext context, PptxPartReader reader, CustomerDataReadScope scope, CustomData target)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(target);
        if (reader.NodeType != XmlNodeType.Element
            || !string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal)
            || !string.Equals(reader.LocalName, CustDataListName, StringComparison.Ordinal))
        {
            throw new ArgumentException("The reader must be on the start tag of p:custDataLst.", nameof(reader));
        }

        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        bool tagsRead = false;
        bool onNext = false;
        while (onNext || reader.Read())
        {
            onNext = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.Depth == depth + 1 && string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal))
            {
                if (string.Equals(reader.LocalName, CustDataName, StringComparison.Ordinal))
                {
                    ReadCustData(reader, scope, target);
                }
                else if (string.Equals(reader.LocalName, TagsName, StringComparison.Ordinal) && !tagsRead)
                {
                    tagsRead = true;
                    ReadTags(context, reader, scope, target);
                }
            }

            // Skip moves to the node after the element, which the next turn of the loop looks at before it reads on.
            reader.Skip();
            onNext = true;
        }
    }

    /// <summary>
    /// Plans the customer data of one owner for a save (SR-DOM-010, SR-DOM-072): the relationships the list needs and the tags part, and the identifiers to write the list with.
    /// </summary>
    /// <param name="data">The customer data of the owner, or <see langword="null"/> for an owner that never created them.</param>
    /// <param name="owner">The name of the part that holds the list in the saved package.</param>
    /// <param name="relationships">The relationships of that part as planned so far; a part with several owners (a slide and its shapes) passes the result of each call to the next.</param>
    /// <param name="items">The custom XML parts of the save.</param>
    /// <param name="names">The names of the save.</param>
    /// <param name="tagSources">What the load read of the tags parts, or <see langword="null"/> for a presentation that was not loaded from a package.</param>
    /// <returns>The plan; its <see cref="CustomerDataPlan.Links"/> is <see langword="null"/> when nothing is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public static CustomerDataPlan Plan(
        CustomData? data,
        PartName owner,
        ImmutableArray<Relationship> relationships,
        CustomXmlPlan items,
        PartNameAllocator names,
        TagsSources? tagSources)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(names);
        if (relationships.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(relationships));
        }

        if (data is null || data.IsEmpty)
        {
            return new CustomerDataPlan(relationships, [], null);
        }

        ImmutableArray<Relationship> current = relationships;
        ImmutableArray<string>.Builder ids = ImmutableArray.CreateBuilder<string>(data.Parts.Count);
        foreach (CustomXmlPart part in data.Parts)
        {
            // A part that the presentation no longer holds is not in the plan; the list drops the reference with the part (FR-DOM-204), so this only guards the writer.
            if (items.TryGetItemName(part, out PartName item))
            {
                current = EnsureRelationship(current, CustomXmlMapper.ItemRelationshipType, owner, item, out string id);
                ids.Add(id);
            }
        }

        ImmutableArray<CustomDataPartContent>.Builder parts = ImmutableArray.CreateBuilder<CustomDataPartContent>(1);
        string? tagsId = null;
        if (TagsMapper.Plan(data.Tags, names, tagSources) is { } tags)
        {
            current = EnsureRelationship(current, TagsRelationshipType, owner, tags.Entry.Name, out string id);
            tagsId = id;
            parts.Add(tags);
        }

        CustomerDataLinks? links = ids.Count == 0 && tagsId is null ? null : new CustomerDataLinks(ids.ToImmutable(), tagsId);
        return new CustomerDataPlan(current, parts.ToImmutable(), links);
    }

    /// <summary>Declares the namespaces that the list uses (<c>r</c>) on the root of the part, before the root is started.</summary>
    /// <param name="namespaces">The namespaces of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void UseNamespaces(NamespaceOrder namespaces)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        _ = namespaces.UseKnown("r");
    }

    /// <summary>Writes the <c>p:custDataLst</c> of a plan at the position of the writer; nothing when the plan has no content (SR-DOM-072).</summary>
    /// <param name="writer">The writer, in the content of the parent element, where the list belongs.</param>
    /// <param name="plan">The plan of the owner.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, CustomerDataPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Links is { } links)
        {
            Write(writer, links);
        }
    }

    /// <summary>Writes <c>p:custDataLst</c> with <c>p:custData</c> for each identifier and a <c>p:tags</c> for the tags (SR-DOM-010).</summary>
    /// <param name="writer">The writer, in the content of the parent element, where the list belongs; its root declares <c>r</c> (<see cref="UseNamespaces"/>).</param>
    /// <param name="links">The relationship identifiers.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, CustomerDataLinks links)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(links);
        writer.StartElement("p", CustDataListName);
        foreach (string id in links.CustomXmlIds)
        {
            writer.StartElement("p", CustDataName, s_idOrder);
            writer.WriteAttribute("r:id", id);
            writer.EndElement();
        }

        if (links.TagsId is { } tagsId)
        {
            writer.StartElement("p", TagsName, s_idOrder);
            writer.WriteAttribute("r:id", tagsId);
            writer.EndElement();
        }

        writer.EndElement();
    }

    /// <summary>
    /// Makes sure that <paramref name="relationships"/> holds an internal relationship of a type to a target: one that is there, with the type of either conformance class, keeps its identifier; otherwise one is appended with
    /// the next free <c>rId</c>.
    /// </summary>
    /// <param name="relationships">The relationships of the source part, as planned so far.</param>
    /// <param name="type">The Transitional relationship type.</param>
    /// <param name="source">The name of the source part in the saved package, which the target is written relative to.</param>
    /// <param name="target">The name of the target part in the saved package.</param>
    /// <param name="id">The identifier of the relationship.</param>
    /// <returns>The relationships, unchanged when the relationship existed.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    internal static ImmutableArray<Relationship> EnsureRelationship(
        ImmutableArray<Relationship> relationships,
        string type,
        PartName source,
        PartName target,
        out string id)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (relationships.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(relationships));
        }

        var ids = new RelationshipIdAllocator();
        foreach (Relationship existing in relationships)
        {
            if (existing.TargetMode == TargetMode.Internal
                && existing.ResolvedTarget == target
                && (string.Equals(OoxmlNamespaces.ToTransitionalRelationshipType(existing.Type), type, StringComparison.Ordinal) || string.Equals(existing.OriginalType, type, StringComparison.Ordinal)))
            {
                id = existing.Id;
                return relationships;
            }

            _ = ids.Reserve(existing.Id);
        }

        id = ids.Allocate();
        var created = new Relationship(id, type, source.MakeRelative(target), TargetMode.Internal) { ResolvedTarget = target };
        return relationships.Add(created);
    }

    private static void ReadCustData(PptxPartReader reader, CustomerDataReadScope scope, CustomData target)
    {
        if (!TryResolve(reader, scope, PartKind.CustomXmlItem, out PartGraphNode? node))
        {
            return;
        }

        if (scope.CustomXml.TryGetPart(node!.Name, out CustomXmlPart? part) && part is not null)
        {
            target.AddPart(part);
        }
        else
        {
            // The item part exists but was not read as an item: it is not in the collection of the presentation.
            reader.Report(DiagnosticDescriptors.RelationshipTargetMissing);
        }
    }

    private static void ReadTags(PptxReadContext context, PptxPartReader reader, CustomerDataReadScope scope, CustomData target)
    {
        if (!TryResolve(reader, scope, PartKind.Tags, out PartGraphNode? node))
        {
            return;
        }

        ImmutableArray<Tag> read = TagsMapper.Read(context, node!.Part, target.Tags);
        scope.Tags.Record(target.Tags, node.Name, read);
    }

    // The node that the r:id of the element on which the reader stands leads to, when its relationship has the type of a part of the expected kind.
    private static bool TryResolve(PptxPartReader reader, CustomerDataReadScope scope, PartKind expected, out PartGraphNode? node)
    {
        node = null;
        string? id = reader.GetAttribute(IdAttribute, PptxNames.Relationships);
        PartGraphEdge? edge = string.IsNullOrEmpty(id) ? null : scope.Owner.FindOutgoing(id);
        if (edge is null)
        {
            // A relationship that the part graph dropped, or that is external, was reported or is none of the list's business; an identifier that no relationship has is the list's own damage.
            if (string.IsNullOrEmpty(id) || scope.Owner.Part.Relationships.GetById(id) is null)
            {
                reader.Report(DiagnosticDescriptors.RelationshipTargetMissing);
            }

            return false;
        }

        if (!PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? row) || row.Kind != expected)
        {
            reader.Report(DiagnosticDescriptors.ContentTypeMismatch);
            return false;
        }

        node = edge.Target;
        return true;
    }
}
