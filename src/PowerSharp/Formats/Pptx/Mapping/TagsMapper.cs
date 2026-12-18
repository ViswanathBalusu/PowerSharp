// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>What a load remembers about the tags part that one <see cref="TagCollection"/> was read from, so that the save can keep the part's name and copy it verbatim while the tags are as they were read.</summary>
/// <param name="Part">The name of the tags part in the source package.</param>
/// <param name="Tags">The tags as the reader put them in the collection, in order: after the repairs of <c>PS0720</c>.</param>
/// <param name="Shared"><see langword="true"/> when an earlier owner was read from the same part; a shared part belongs to its first owner, and this owner is saved with a part of its own.</param>
internal sealed record LoadedTags(PartName Part, ImmutableArray<Tag> Tags, bool Shared);

/// <summary>
/// The tags parts that a load read, by the collection that holds their tags (spec 07 section 4.11, SR-DOM-071): the memory of the load that
/// <see cref="TagsMapper.Plan"/> reads. Owners that were not read from a part are not in it.
/// </summary>
/// <remarks>The collection belongs to one load and one thread, like the presentation it describes.</remarks>
internal sealed class TagsSources
{
    private readonly Dictionary<TagCollection, LoadedTags> _byCollection = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PartName> _read = [];

    /// <summary>Gets the number of collections that were read from a tags part.</summary>
    public int Count => _byCollection.Count;

    /// <summary>Finds what a collection was read from.</summary>
    /// <param name="tags">The tags of an owner.</param>
    /// <param name="loaded">The part and the tags as read, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the collection was read from a tags part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tags"/> is <see langword="null"/>.</exception>
    public bool TryGet(TagCollection tags, out LoadedTags? loaded)
    {
        ArgumentNullException.ThrowIfNull(tags);
        return _byCollection.TryGetValue(tags, out loaded);
    }

    internal void Record(TagCollection tags, PartName part, ImmutableArray<Tag> read)
    {
        bool shared = !_read.Add(part);
        _byCollection[tags] = new LoadedTags(part, read, shared);
    }
}

/// <summary>
/// Maps a tags part (<c>ppt/tags/tagN.xml</c>, <c>p:tagLst</c> with <c>p:tag@name@val</c>) to a <see cref="TagCollection"/> and back (spec 07 section 4.11,
/// SR-DOM-071, SR-DOM-072, FR-DOM-205; spec 21 section 5.2, ECMA-376 Part 1 section 19.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> puts the <c>p:tag</c> elements of the part into the collection in file order with
/// <see cref="TagCollection.AddLoaded"/>: a tag with an empty or missing name, and a tag whose name equals that of an earlier one ignoring case, is dropped, and
/// <c>PS0720</c> is reported once for the load. The values are the attribute text as written: <c>name</c> and <c>val</c> are <c>xsd:string</c>, not
/// <c>ST_Xstring</c>, so no escape is resolved. A part whose root is not <c>p:tagLst</c> reads as no tags (<c>PS2108</c>), and a part that is not
/// well-formed reads as far as it can (<c>PS2103</c>); the tags read so far stay.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Plan"/> plans the part of one owner, <see cref="WritePart"/> writes it: <c>p:tag</c> in the order of the collection, each with
/// <c>name</c> and <c>val</c> (an empty value is written as <c>val=""</c>). An empty collection plans no part (SR-DOM-072). A text with a character that XML 1.0 forbids
/// cannot be written as it is; it is written with the <c>_xHHHH_</c> escapes of <c>ST_Xstring</c> instead of failing the save, which is how Office writes such text elsewhere.
/// </para>
/// <para>
/// <b>Verbatim copy.</b> A collection that was read from a part and still holds the tags it was read with keeps the name of the part and is not marked changed,
/// so the planner copies the entry from the source; any other collection gets a new part with the next free name of <c>/ppt/tags/tag{n}.xml</c>.
/// </para>
/// </remarks>
internal static class TagsMapper
{
    private const string TagListName = "tagLst";
    private const string TagName = "tag";
    private const string NameAttribute = "name";
    private const string ValueAttribute = "val";

    private static readonly PptxAttributeOrder s_tagOrder = new(NameAttribute, ValueAttribute);

    /// <summary>Reads a tags part into the tags of an owner (SR-DOM-071).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="part">The tags part.</param>
    /// <param name="target">The tags of the owner, which the tags are appended to; <see cref="TagCollection.MaxCount"/> is set from the limits of the load.</param>
    /// <returns>The tags of <paramref name="target"/> after the part was read, in order.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The part is longer than the limits of the load allow, or holds more tags than <c>MaxTagsPerOwner</c>.</exception>
    public static ImmutableArray<Tag> Read(PptxReadContext context, OpcPart part, TagCollection target)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(target);
        target.MaxCount = context.Scope.Limits.MaxTagsPerOwner;
        try
        {
            using PptxPartReader reader = context.OpenPart(part);
            if (reader.MoveToContent() != XmlNodeType.Element || !IsTagList(reader))
            {
                reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            }
            else
            {
                ReadTags(context, reader, target);
            }
        }
        catch (XmlException exception)
        {
            int? line = exception.LineNumber > 0 ? exception.LineNumber : null;
            int? column = line is not null && exception.LinePosition > 0 ? exception.LinePosition : null;
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.PartUnreadable, new DiagnosticLocation(PartName: part.Name.Value, Line: line, Column: column));
        }

        return [.. target];
    }

    /// <summary>
    /// Plans the tags part of one owner (SR-DOM-071, SR-DOM-072): no part for an empty collection; otherwise the part as the planner needs it, with the name and the
    /// source of the part the tags were read from when they are as they were read, and with a new name otherwise.
    /// </summary>
    /// <param name="tags">The tags of the owner.</param>
    /// <param name="names">The names of the save; the loaded names are reserved in it already.</param>
    /// <param name="sources">What the load read, or <see langword="null"/> for a presentation that was not loaded from a package.</param>
    /// <returns>The part with the content writer, or <see langword="null"/> when <paramref name="tags"/> is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tags"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    public static CustomDataPartContent? Plan(TagCollection tags, PartNameAllocator names, TagsSources? sources)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(names);
        if (tags.Count == 0)
        {
            return null;
        }

        LoadedTags? loaded = null;
        if (sources is not null && sources.TryGet(tags, out LoadedTags? found) && found is { Shared: false })
        {
            loaded = found;
        }

        PartName name;
        if (loaded is not null)
        {
            _ = names.Reserve(loaded.Part);
            name = loaded.Part;
        }
        else
        {
            name = names.Allocate(PartKind.Tags);
        }

        PptxPartRow row = PptxPartTable.Get(PartKind.Tags);
        bool changed = loaded is null || !loaded.Tags.AsSpan().SequenceEqual(SnapshotOf(tags).AsSpan());
        var planned = new PlannedPart(name, row.WriteContentType!, [])
        {
            Source = loaded?.Part,
            ContentChanged = changed,
        };
        string partName = name.Value;
        return new CustomDataPartContent(
            new PartPlanEntry(planned, PartKind.Tags),
            (output, scope, conformance) => WritePart(tags, output, scope, partName, conformance));
    }

    /// <summary>Writes a tags part: <c>p:tagLst</c> with one <c>p:tag</c> for each tag, in order (SR-DOM-071).</summary>
    /// <param name="tags">The tags.</param>
    /// <param name="output">The stream of the part; it stays open.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part, for diagnostics.</param>
    /// <param name="conformance">The conformance class of the save; not <see cref="OoxmlConformance.AsLoaded"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public static void WritePart(TagCollection tags, Stream output, OperationScope scope, string partName, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ArgumentNullException.ThrowIfNull(tags);
        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        writer.StartRoot(TagListName, new NamespaceOrder("p", PptxNames.PresentationMl));
        foreach (Tag tag in tags)
        {
            writer.StartElement("p", TagName, s_tagOrder);
            writer.WriteAttribute(NameAttribute, EscapeUnrepresentable(tag.Name));
            writer.WriteAttribute(ValueAttribute, EscapeUnrepresentable(tag.Value));
            writer.EndElement();
        }

        writer.EndElement();
        writer.Complete();
    }

    private static void ReadTags(PptxReadContext context, PptxPartReader reader, TagCollection target)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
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

            if (reader.Depth == depth + 1 && IsTag(reader))
            {
                _ = target.AddLoaded(reader.GetAttribute(NameAttribute), reader.GetAttribute(ValueAttribute), context.Scope.Diagnostics);
            }

            // Skip moves to the node after the element, which the next turn of the loop looks at before it reads on.
            reader.Skip();
            onNext = true;
        }
    }

    private static bool IsTagList(PptxPartReader reader)
    {
        return string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, TagListName, StringComparison.Ordinal);
    }

    private static bool IsTag(PptxPartReader reader)
    {
        return string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, TagName, StringComparison.Ordinal);
    }

    private static ImmutableArray<Tag> SnapshotOf(TagCollection tags)
    {
        return [.. tags];
    }

    // Plain text goes out as it is; text that XML 1.0 cannot hold goes out escaped, so that a save never fails on the content of a tag.
    internal static string EscapeUnrepresentable(string text)
    {
        return NeedsEscape(text) ? OoxmlValues.EncodeXstring(text) : text;
    }

    private static bool NeedsEscape(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x20 && c is not ('\t' or '\n' or '\r'))
            {
                return true;
            }

            if (c is '\uFFFE' or '\uFFFF')
            {
                return true;
            }

            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                return true;
            }
        }

        return false;
    }
}
