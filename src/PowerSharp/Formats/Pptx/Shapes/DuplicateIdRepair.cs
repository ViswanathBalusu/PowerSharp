// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>A shape that <see cref="DuplicateIdRepair"/> gave a new ID because its own was already in use in the tree.</summary>
/// <param name="Shape">The shape, or <see langword="null"/> for one inside an element that is kept as raw XML.</param>
/// <param name="OldId">The ID the file declared.</param>
/// <param name="NewId">The ID the shape has now.</param>
/// <param name="Name">The name of the shape, for the diagnostic.</param>
internal readonly record struct RenumberedShape(Shape? Shape, uint OldId, uint NewId, string Name);

/// <summary>
/// Settles the shape IDs of a tree that was read from a file: detects duplicate <c>cNvPr@id</c> values, renumbers the later ones above the largest ID of the
/// tree and reports <c>PS0902</c> for each (spec 09 sections 6.14 and 3.7, FR-SHP-270, FR-SHP-271, FR-SHP-274, FR-SHP-275, IR-ARC-011).
/// </summary>
/// <remarks>
/// <para>
/// <b>When it runs.</b> <see cref="ShapeTreeReader.Read"/> builds the tree with <see cref="ShapeTree.IsIdAssignmentDeferred"/> set, so shapes that join it keep the ID they
/// were read with and the allocator of the tree is not touched, then calls <see cref="Run"/> once the whole tree is there. The IDs are therefore final before the
/// allocator issues any of them: the largest ID of the tree is known before the first duplicate is renumbered, and a duplicate never takes an ID that a shape later in
/// the file declares (which an allocation on arrival would, because it starts from the highest ID seen so far; found by T38.01.06).
/// </para>
/// <para>
/// <b>The algorithm</b> follows section 6.14 in document order, which the walk of <see cref="ShapeTree.Descendants"/> is (the root first, a group before its children):
/// the first shape that has an ID keeps it, a later shape with the same ID is a duplicate, the ID of the root of the tree is taken by the root, and a shape that has no
/// ID (an unknown element) is not a duplicate and is not reported. The IDs that the other branches of an <c>mc:AlternateContent</c> block declare are aliases: they raise
/// the largest ID, so that no new ID is one of them, but they never make a shape a duplicate. Every shape that needs an ID then receives the next one above the largest, in
/// document order, from the allocator of the tree, which never allocates 0 or an ID above 2,147,483,647. The ID 0 of a file is a valid ID and is kept unless it is a duplicate
/// (FR-SHP-275).
/// </para>
/// <para>
/// <b>Branches and references.</b> Only the shape of the selected branch is in the model. The writer compares its ID with the one of the selected branch as read and patches
/// the new ID into the shape of every other branch (SR-SHP-072, <see cref="AlternateContentShapeWriter"/>), so the ID is rewritten in every branch without this class touching
/// the block. The same holds for a shape that is kept as raw XML (<see cref="RawShapeIds"/>): its own ID and those of the shapes inside it are settled where they stand, and a new one is
/// put into its element. An element without any ID takes the next free one of each read, because it has no place to keep it. References that the file holds (connector ends, animation targets, comment anchors) are not rewritten and keep naming the first occurrence (FR-SHP-272).
/// </para>
/// </remarks>
internal static class DuplicateIdRepair
{
    private const string CommonProperties = "cNvPr";

    private static readonly XmlReaderSettings s_settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        ConformanceLevel = ConformanceLevel.Fragment,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>
    /// Settles the IDs of a tree that was read with <see cref="ShapeTree.IsIdAssignmentDeferred"/> and reports <c>PS0902</c> for every shape that was renumbered, in
    /// document order.
    /// </summary>
    /// <param name="tree">The tree; the IDs of its shapes were assigned outside any tree, by the reader.</param>
    /// <param name="reader">The reader of the part, which locates the diagnostics.</param>
    /// <returns>The renumbered shapes, in document order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tree"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Every shape ID of the tree is used.</exception>
    public static IReadOnlyList<RenumberedShape> Run(ShapeTree tree, PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(reader);
        IReadOnlyList<RenumberedShape> repaired = Repair(tree, CollectAliases(tree));
        foreach (RenumberedShape shape in repaired)
        {
            Report(reader, shape);
        }

        return repaired;
    }

    /// <summary>
    /// Settles the IDs of the shapes of a tree that have none of the tree's yet: keeps the first of each ID, reserves the aliases, then gives every other shape a new ID.
    /// Shapes the tree issued an ID to already are left alone.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="aliases">The IDs that other branches of <c>mc:AlternateContent</c> blocks of the tree declare; they raise the largest ID.</param>
    /// <returns>The shapes that were renumbered because their ID was a duplicate, in document order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tree"/> or <paramref name="aliases"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Every shape ID of the tree is used.</exception>
    internal static IReadOnlyList<RenumberedShape> Repair(ShapeTree tree, IEnumerable<uint> aliases)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(aliases);

        // Pass 1, in document order: the first shape with an ID keeps it. The others wait for pass 3, so that the aliases of pass 2 are taken before any new ID is issued.
        // The IDs in an element that is kept as raw XML count where it stands: the first is the ID of the shape, the others are IDs of the tree that no shape of the model has.
        var pending = new List<(Shape? Shape, bool Duplicate, KeptElement? Kept, int Index)>();
        var kept = new List<KeptElement>();
        HashSet<uint> taken = [tree.RootId];
        foreach ((ModelNode holder, Shape? shape, PreservedPayload? element) in RawShapeIds.Enumerate(tree))
        {
            if (shape is not null && ReferenceEquals(shape.IdTree, tree))
            {
                _ = taken.Add(shape.Id);
                continue;
            }

            KeptElement? raw = element is not null && RawShapeIds.Find(element) is { Count: > 0 } ids ? new KeptElement(holder, element, ids, []) : null;
            if (raw is not null)
            {
                kept.Add(raw);
            }

            if (shape is not null)
            {
                bool hasOwn = raw is not null && raw.Ids[0].Role == RawShapeIdRole.Own;
                if (hasOwn && !shape.HasId)
                {
                    shape.SetIdFromFile(raw!.Ids[0].Id);
                }

                if (tree.TryAdoptReadId(shape))
                {
                    _ = taken.Add(shape.Id);
                }
                else
                {
                    pending.Add((shape, shape.HasId, hasOwn ? raw : null, 0));
                }
            }

            for (int i = 0; i < (raw?.Ids.Count ?? 0); i++)
            {
                RawShapeId id = raw!.Ids[i];
                if (id.Role != RawShapeIdRole.Nested && (id.Role != RawShapeIdRole.Own || shape is not null))
                {
                    continue;
                }

                if (taken.Add(id.Id))
                {
                    tree.ReserveAliasId(id.Id);
                }
                else
                {
                    pending.Add((null, true, raw, i));
                }
            }
        }

        foreach (uint alias in aliases)
        {
            tree.ReserveAliasId(alias);
        }

        // Pass 3, in document order: the next ID above the largest, which section 6.14 calls max + 1.
        var renumbered = new List<RenumberedShape>();
        foreach ((Shape? shape, bool duplicate, KeptElement? raw, int index) in pending)
        {
            // The allocator issues IDs to shapes only, so a new one stands for the element that the model does not have.
            Shape target = shape ?? new GroupShape();
            uint oldId = shape?.Id ?? raw!.Ids[index].Id;
            tree.AssignNewId(target);
            if (duplicate)
            {
                raw?.Replacements.Add(index, target.Id);
                renumbered.Add(new RenumberedShape(shape, oldId, target.Id, raw is null ? target.Name : raw.Ids[index].Name));
            }
        }

        foreach (KeptElement raw in kept)
        {
            if (raw.Replacements.Count > 0)
            {
                Store(raw.Holder, raw.Element, RawShapeIds.Replace(raw.Element, raw.Ids, raw.Replacements));
            }
        }

        return renumbered;
    }

    private static void Store(ModelNode holder, PreservedPayload old, PreservedPayload element)
    {
        switch (holder)
        {
            case UnknownShape unknown:
                unknown.ReplaceElement(element);
                break;
            case UnknownContentPart part:
                part.ReplaceElement(element);
                break;
            default:
                PreservedContent content = holder.Preserved;
                PreservedPayload[] payloads = content.SnapshotPayloads();
                payloads[content.IndexOf(old)] = element;
                content.RestorePayloads(payloads);
                break;
        }
    }

    private sealed record KeptElement(ModelNode Holder, PreservedPayload Element, List<RawShapeId> Ids, Dictionary<int, uint> Replacements);

    /// <summary>
    /// Finds the IDs that the branches of the <c>mc:AlternateContent</c> blocks of a tree declare: every <c>cNvPr@id</c> in the raw XML of a block that the tree or one of its
    /// groups holds. They include the ID of the shape of the selected branch, which does no harm, and the IDs in elements that are kept as raw XML.
    /// </summary>
    /// <param name="tree">The tree, read with the preserver of its part; without one no block was recorded and there are none.</param>
    /// <returns>The IDs, in document order, repeats included.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tree"/> is <see langword="null"/>.</exception>
    internal static List<uint> CollectAliases(ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var aliases = new List<uint>();
        ReadBlocks(tree, aliases);
        foreach (Shape shape in tree.Descendants())
        {
            if (shape is GroupShape group)
            {
                ReadBlocks(group, aliases);
            }

            if (shape is UnknownGraphicFrame frame)
            {
                aliases.AddRange(RawShapeIds.Find(frame.GraphicData).Select(static id => id.Id));
            }
        }

        foreach ((_, _, PreservedPayload? element) in RawShapeIds.Enumerate(tree))
        {
            if (element is not null)
            {
                aliases.AddRange(RawShapeIds.Find(element).Select(static id => id.Id));
            }
        }

        return aliases;
    }

    private static void ReadBlocks(ModelNode container, List<uint> aliases)
    {
        if (container.PreservedOrNull is not { } content)
        {
            return;
        }

        foreach (PreservedPayload payload in content)
        {
            if (payload.Kind == PreservedKind.AlternateContent && payload.Text is { Length: > 0 } text)
            {
                ReadBlock(payload, text, aliases);
            }
        }
    }

    // Every p:cNvPr of the block, in any of its branches. The declarations the payload needs are the ones its text does not repeat. Text that cannot be read, which only a
    // block of a damaged part can be, gives the aliases found before the fault.
    private static void ReadBlock(PreservedPayload payload, string text, List<uint> aliases)
    {
        if (RawXmlScan.TryGetIds(text, CommonProperties, aliases))
        {
            return;
        }

        try
        {
            // Only local names are looked at, so that the declarations do not matter to XML that is well-formed without them.
            using XmlReader xml = SafeXml.TryCreatePieceReader(text, s_settings) ?? CreateReader(payload, text);
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element
                    && string.Equals(xml.LocalName, CommonProperties, StringComparison.Ordinal)
                    && uint.TryParse(xml.GetAttribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out uint id))
                {
                    aliases.Add(id);
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or ArgumentException)
        {
            // The block is kept as it is and written back; only its aliases are lost, which can leave a new ID equal to one of them.
        }
    }

    private static XmlReader CreateReader(PreservedPayload payload, string text)
    {
        var namespaces = new XmlNamespaceManager(new NameTable());
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            namespaces.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
        }

        return XmlReader.Create(new StringReader(text), s_settings, new XmlParserContext(null, namespaces, null, XmlSpace.None));
    }

    private static void Report(PptxPartReader reader, RenumberedShape shape)
    {
        // The new ID is unique in the tree, so it separates the reports of one part (FR-DIA-042).
        string newId = MessageText.Invariant(shape.NewId);
        reader.Report(
            DiagnosticDescriptors.DuplicateShapeIDRepaired,
            [
                new KeyValuePair<string, string>("part", MessageText.Sanitize(reader.PartName)),
                new KeyValuePair<string, string>("oldId", MessageText.Invariant(shape.OldId)),
                new KeyValuePair<string, string>("newId", newId),
                new KeyValuePair<string, string>("name", MessageText.Sanitize(shape.Name)),
            ],
            newId);
    }
}
