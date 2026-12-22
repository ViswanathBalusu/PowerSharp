// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>
/// What the read of a theme part or theme override part needs to record where the relationships of the part lead: the reader of the image parts of the load and the
/// presentation that is loaded, whose image collection it fills.
/// </summary>
/// <param name="Reader">The reader of the image parts of the load.</param>
/// <param name="Presentation">The presentation that is loaded.</param>
internal sealed record ThemeImages(ImagePartReader Reader, Presentation Presentation);

/// <summary>The relationships of a planned theme or theme override part, and the map that gives the identifiers of its payloads.</summary>
/// <param name="Relationships">The relationships the part is written with.</param>
/// <param name="RelationshipIds">The map from an identifier as read to the identifier of the saved part, or <see langword="null"/> to keep every identifier.</param>
/// <param name="KeepsSource">
/// <see langword="true"/> when the part was read from the part it is saved to and still refers to the same relationships, so that the planner may copy it verbatim
/// when nothing else changed.
/// </param>
internal sealed record ThemeRelationshipPlan(ImmutableArray<Relationship> Relationships, Func<string, string?>? RelationshipIds, bool KeepsSource);

/// <summary>
/// Records the targets of the relationships of a theme part or theme override part on the nodes that the read made (<see cref="Capture"/>), and plans the relationships of
/// the part that a save writes from a theme or override, whether that is the one that was read or a copy that an assignment gave to another owner (<see cref="Plan"/>)
/// (spec 08 open question 8, FR-THM-002, FR-THM-100, FR-THM-101, SR-THM-020).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The identifiers of the payloads of a node are the identifiers of the part, so they mean nothing once a copy of the node leaves it. <see cref="Capture"/> asks
/// the reader of the image parts where each identifier of each node leads (an image of the presentation, an external link, any other external target) and records the answer
/// on the node (<see cref="ThemeRelationshipTargets"/>); every copy of the node carries it.
/// </para>
/// <para>
/// <b>Saving.</b> A theme whose identifiers all come from the part that it is saved with (the same load, the same source part) keeps them, and so keeps the relationships of
/// the loaded part for the identifiers its content still refers to (<see cref="ThemePartWiring.KeepReferenced"/>): an unedited theme is written back unchanged. Any other
/// theme, a copy that was assigned to another master, to the notes master, to a master of another presentation or into an override, gets a new relationship for each target in
/// the part it is saved with and a map from the identifiers it carries to the new ones, which the writer applies to every payload (<see cref="ThemePartWriter"/>). The images
/// are the ones of the presentation that is saved: <see cref="ThemeRelationshipTargets.Attach"/> took them in when the copy was assigned, and takes them in again here, which
/// changes nothing when it did.
/// </para>
/// <para>
/// The identifiers of one part are one name space, so two nodes of one theme that carry the same identifier for different targets cannot both be kept; the first node in
/// <see cref="ThemeNodes"/> order wins. A theme gets such nodes only by being put together from the parts of several sources, which no operation of the model does.
/// </para>
/// </remarks>
internal static class ThemeRelationshipWiring
{
    /// <summary>
    /// Records where the relationships of a part that was read lead on the nodes that the read made: for every node whose payloads refer to a relationship, the images (which
    /// the load takes into the presentation now) and the external targets.
    /// </summary>
    /// <param name="nodes">The nodes of the theme or override that was read (<see cref="ThemeNodes"/>).</param>
    /// <param name="part">The part that was read, with its relationships.</param>
    /// <param name="images">The image reader and the presentation of the load.</param>
    /// <param name="load">What identifies the load: the <see cref="ThemePartSources"/> that remembers the part.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Capture(IEnumerable<ModelNode> nodes, PartGraphNode part, ThemeImages images, object load)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(load);
        RelationshipBlipHost host = images.Reader.CreateHost(part.Part.Relationships);
        foreach (ModelNode node in nodes)
        {
            List<string> ids = ThemeRelationshipReferences.OfNode(node);
            if (ids.Count == 0)
            {
                continue;
            }

            var targets = new Dictionary<string, ThemeRelationshipTarget>(StringComparer.Ordinal);
            foreach (RawRelationship raw in RawXmlRelationships.Capture(Carrier(ids), host))
            {
                if (ToTarget(raw, images.Presentation) is { } target)
                {
                    targets[raw.Id] = target;
                }
            }

            if (targets.Count > 0)
            {
                ThemeRelationshipTargets.Set(node, new ThemeTargetSet(targets, load, part.Name.Value));
            }
        }
    }

    /// <summary>Plans the relationships of the part that a theme or an override is saved with, and the map of its identifiers.</summary>
    /// <param name="nodes">The nodes of the theme or override (<see cref="ThemeNodes"/>).</param>
    /// <param name="referenced">The identifiers that the content refers to (<see cref="ThemeRelationshipReferences"/>).</param>
    /// <param name="found">The part that the owner was read from, or <see langword="null"/>.</param>
    /// <param name="sources">What the load read, or <see langword="null"/>.</param>
    /// <param name="images">The writer of the image parts of the save, or <see langword="null"/> for a caller that has none, which keeps every identifier.</param>
    /// <param name="presentation">The presentation that is saved, which the owner of the theme belongs to, or <see langword="null"/>.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="nodes"/> or <paramref name="referenced"/> is <see langword="null"/>.</exception>
    internal static ThemeRelationshipPlan Plan(
        IReadOnlyList<ModelNode> nodes,
        HashSet<string> referenced,
        LoadedThemePart? found,
        ThemePartSources? sources,
        ImagePartWriter? images,
        Presentation? presentation)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(referenced);
        ImmutableArray<Relationship> loaded = ThemePartWiring.KeepReferenced(found?.Relationships ?? default, referenced);
        if (referenced.Count == 0 || images is null || presentation is null || !LeavesItsPart(nodes, found, sources))
        {
            return new ThemeRelationshipPlan(images is null ? loaded : Translate(loaded, images), null, found is { Shared: false });
        }

        ThemeRelationshipTargets.Attach(presentation, nodes);
        var relationships = new RelationshipCollection();
        RelationshipBlipWriteHost host = images.CreateHost(relationships);
        var map = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (ModelNode node in nodes)
        {
            if (!ThemeRelationshipTargets.TryGet(node, out ThemeTargetSet? set) || set is null)
            {
                continue;
            }

            foreach (string id in ThemeRelationshipReferences.OfNode(node))
            {
                if (!map.ContainsKey(id) && set.Targets.TryGetValue(id, out ThemeRelationshipTarget target))
                {
                    map.Add(id, AddRelationship(host, target));
                }
            }
        }

        return new ThemeRelationshipPlan([.. relationships], id => map.TryGetValue(id, out string? written) ? written : null, KeepsSource: false);
    }

    // Whether some node carries targets that were read from another part than the one the owner is saved with: another load, another presentation, or another part of this one.
    private static bool LeavesItsPart(IReadOnlyList<ModelNode> nodes, LoadedThemePart? found, ThemePartSources? sources)
    {
        foreach (ModelNode node in nodes)
        {
            if (ThemeRelationshipTargets.TryGet(node, out ThemeTargetSet? set)
                && set is not null
                && (found is null
                    || !ReferenceEquals(set.Load, sources)
                    || !string.Equals(set.Part, found.Part.Value, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    // The relationships of a loaded part name the parts of the source package; the plan is in the names of the saved package, which an image part may not keep.
    private static ImmutableArray<Relationship> Translate(ImmutableArray<Relationship> relationships, ImagePartWriter images)
    {
        if (relationships.IsDefaultOrEmpty)
        {
            return relationships;
        }

        ImmutableArray<Relationship>.Builder translated = ImmutableArray.CreateBuilder<Relationship>(relationships.Length);
        foreach (Relationship relationship in relationships)
        {
            translated.Add(
                relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } source
                && string.Equals(relationship.Type, RelationshipBlipWriteHost.ImageRelationshipType, StringComparison.Ordinal)
                && images.GetWrittenPart(source) is { } written
                    ? relationship with { ResolvedTarget = written }
                    : relationship);
        }

        return translated.MoveToImmutable();
    }

    private static string? AddRelationship(RelationshipBlipWriteHost host, ThemeRelationshipTarget target)
    {
        if (target.Image is { } image)
        {
            return host.AddImageRelationship(image.Reference, target.IsImageLayer ? BlipImageRole.ImageLayer : BlipImageRole.Image);
        }

        if (target.ExternalTarget is not { } external)
        {
            return null;
        }

        return string.Equals(target.Type, RelationshipBlipWriteHost.ImageRelationshipType, StringComparison.Ordinal)
            ? host.AddLinkRelationship(new Uri(external, UriKind.RelativeOrAbsolute))
            : host.KeepOtherRelationship(new Relationship("rId0", target.Type ?? string.Empty, external, TargetMode.External));
    }

    private static ThemeRelationshipTarget? ToTarget(RawRelationship raw, Presentation presentation)
    {
        if (raw.Image is { } image)
        {
            return presentation.Images.Find(image) is { } found ? new ThemeRelationshipTarget(found, null, null, raw.IsImageLayer) : null;
        }

        if (raw.Link is { } link)
        {
            return new ThemeRelationshipTarget(null, RelationshipBlipWriteHost.ImageRelationshipType, link.OriginalString, raw.IsImageLayer);
        }

        return raw.Other is { TargetMode: TargetMode.External } other ? new ThemeRelationshipTarget(null, other.Type, other.Target, false) : null;
    }

    // One element with every identifier as the value of an attribute of the relationships namespace, which is what RawXmlRelationships.Capture looks for.
    private static string Carrier(List<string> ids)
    {
        XNamespace relationships = OoxmlNamespaces.RelationshipsTransitional;
        var element = new XElement("ids");
        for (int i = 0; i < ids.Count; i++)
        {
            element.Add(new XAttribute(relationships + ("i" + i.ToString(CultureInfo.InvariantCulture)), ids[i]));
        }

        return element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }
}
