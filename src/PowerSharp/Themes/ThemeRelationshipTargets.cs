// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Pictures;

namespace PowerSharp.Themes;

/// <summary>
/// What a relationship identifier inside the preserved content of a theme node leads to (spec 08 open question 8): an image of a presentation, or an external target.
/// The identifier belongs to the part the node was read from, so a copy of the node, which another part or another presentation gets, needs the target to name its
/// relationship there (FR-THM-002, FR-THM-100, FR-THM-101).
/// </summary>
/// <param name="Image">The image of an internal relationship that led to an image part, or <see langword="null"/>. It is an image of the presentation the node was read in, until <see cref="ThemeRelationshipTargets.Attach"/> imports it.</param>
/// <param name="Type">The relationship type of an external relationship, or <see langword="null"/>.</param>
/// <param name="ExternalTarget">The target of an external relationship, as written, or <see langword="null"/>.</param>
/// <param name="IsImageLayer">Whether the relationship has the HD Photo type, which the original image of an image layer has.</param>
internal readonly record struct ThemeRelationshipTarget(PresentationImage? Image, string? Type, string? ExternalTarget, bool IsImageLayer);

/// <summary>The targets of the relationship identifiers in the payloads of one theme node, and the part they were read from.</summary>
internal sealed class ThemeTargetSet
{
    /// <summary>Initializes a set.</summary>
    /// <param name="targets">The target of each identifier that leads somewhere, by identifier. The set keeps the dictionary and never changes it.</param>
    /// <param name="load">What identifies the load that read the part: the identifiers are the ones of that part and no other.</param>
    /// <param name="part">The name of the part in the source package.</param>
    internal ThemeTargetSet(IReadOnlyDictionary<string, ThemeRelationshipTarget> targets, object load, string part)
    {
        Targets = targets;
        Load = load;
        Part = part;
    }

    /// <summary>Gets the target of each identifier that leads somewhere.</summary>
    internal IReadOnlyDictionary<string, ThemeRelationshipTarget> Targets { get; }

    /// <summary>Gets what identifies the load that read the part.</summary>
    internal object Load { get; }

    /// <summary>Gets the name of the part the identifiers were read from, in the source package.</summary>
    internal string Part { get; }
}

/// <summary>
/// Carries the targets of the relationships of theme nodes through clones and assignments. The reader of a theme part or theme override part records the targets on the
/// nodes it makes (<see cref="Set"/>), every <c>Clone</c> of a node copies them (<see cref="ThemeCloning.CopyPreserved"/>), and what takes a clone into a presentation
/// calls <see cref="Attach"/>, which takes the images into the presentation (also one of another presentation, whose bytes then are in its blob store) and records that the
/// node uses them, so that an image that only a theme refers to counts as used by every owner and is not removed as unused (FR-IMG-047). The writer gives each target an
/// identifier in the part it writes.
/// </summary>
/// <remarks>
/// The sets are kept in a table keyed by node, because the payloads that hold the identifiers are immutable and shared by the copies; a set is immutable too, so the copy of a
/// node shares the set of its source. A node that has no set keeps its identifiers as they are, which is right while it stays in the part it was read from.
/// </remarks>
internal static class ThemeRelationshipTargets
{
    private static readonly ConditionalWeakTable<ModelNode, ThemeTargetSet> s_sets = new();

    /// <summary>Gets the targets that a node carries.</summary>
    /// <param name="node">The node.</param>
    /// <param name="set">The set, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the node carries targets.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    internal static bool TryGet(ModelNode node, out ThemeTargetSet? set)
    {
        ArgumentNullException.ThrowIfNull(node);
        return s_sets.TryGetValue(node, out set);
    }

    /// <summary>Records the targets of a node, replacing the ones it carried.</summary>
    /// <param name="node">The node.</param>
    /// <param name="set">The targets.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Set(ModelNode node, ThemeTargetSet set)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(set);
        s_sets.AddOrUpdate(node, set);
    }

    /// <summary>Gives a copy of a node the targets of its source.</summary>
    /// <param name="source">The node that was copied.</param>
    /// <param name="copy">The copy.</param>
    internal static void Copy(ModelNode source, ModelNode copy)
    {
        if (s_sets.TryGetValue(source, out ThemeTargetSet? set))
        {
            s_sets.AddOrUpdate(copy, set);
        }
    }

    /// <summary>
    /// Takes the images that the targets of nodes lead to into a presentation and records that each node uses them: an image of another presentation is copied into the blob
    /// store of this one first. Calling it again for the same nodes changes nothing.
    /// </summary>
    /// <param name="presentation">The presentation that the nodes are going to belong to.</param>
    /// <param name="nodes">The nodes of a theme or a theme override (<see cref="ThemeNodes"/>).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The bytes of an image do not fit the blob store of the presentation.</exception>
    /// <exception cref="ObjectDisposedException">One of the presentations has been disposed.</exception>
    internal static void Attach(Presentation presentation, IEnumerable<ModelNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(nodes);
        foreach (ModelNode node in nodes)
        {
            if (!s_sets.TryGetValue(node, out ThemeTargetSet? set))
            {
                continue;
            }

            Dictionary<string, ThemeRelationshipTarget>? imported = null;
            foreach ((string id, ThemeRelationshipTarget target) in set.Targets)
            {
                if (target.Image is not { } image)
                {
                    continue;
                }

                PresentationImage own = presentation.Images.Import(image);
                if (!ReferenceEquals(own, image))
                {
                    imported ??= new Dictionary<string, ThemeRelationshipTarget>(set.Targets, StringComparer.Ordinal);
                    imported[id] = target with { Image = own };
                }

                presentation.Images.AddPreservedUsage(own.Reference, node, id);
            }

            if (imported is not null)
            {
                s_sets.AddOrUpdate(node, new ThemeTargetSet(imported, set.Load, set.Part));
            }
        }
    }

    /// <summary>Takes the images of a theme into a presentation, for a theme that belongs to a master of it (<see cref="Attach"/>).</summary>
    /// <param name="presentation">The presentation, or <see langword="null"/> when the owner of the theme belongs to none, which changes nothing.</param>
    /// <param name="theme">The theme.</param>
    internal static void AttachTheme(Presentation? presentation, Theme theme)
    {
        if (presentation is not null)
        {
            Attach(presentation, ThemeNodes.Of(theme));
        }
    }

    /// <summary>
    /// Gets the presentation that the owner of a node belongs to, also while the owner is detached: a page is created for one presentation and never joins another
    /// (INV-DOM-1), and an override of a page belongs to its page's.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The presentation, or <see langword="null"/> for a node that no page owns and no presentation holds.</returns>
    internal static Presentation? PresentationOf(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is SlideBase page)
            {
                return page.HomePresentation;
            }
        }

        return node.Presentation;
    }

    /// <summary>Takes the images of one theme node into a presentation (<see cref="Attach"/>).</summary>
    /// <param name="presentation">The presentation, or <see langword="null"/> when the owner of the node belongs to none, which changes nothing.</param>
    /// <param name="node">The node, or <see langword="null"/>, which changes nothing.</param>
    internal static void AttachNode(Presentation? presentation, ModelNode? node)
    {
        if (presentation is not null && node is not null)
        {
            Attach(presentation, [node]);
        }
    }

    /// <summary>Takes the images of a theme override into a presentation (<see cref="Attach"/>).</summary>
    /// <param name="presentation">The presentation, or <see langword="null"/> when the override belongs to none, which changes nothing.</param>
    /// <param name="themeOverride">The override, or <see langword="null"/>, which changes nothing.</param>
    internal static void AttachOverride(Presentation? presentation, ThemeOverride? themeOverride)
    {
        if (presentation is not null && themeOverride is not null)
        {
            Attach(presentation, ThemeNodes.Of(themeOverride));
        }
    }
}
