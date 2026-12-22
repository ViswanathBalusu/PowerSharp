// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>A part that a save may write, as the plan assembly needs to know it (spec 21 section 3.3, step 2).</summary>
/// <param name="Part">
/// The part as the planner sees it: its name in the saved package, content type and relationships, internal targets resolved to the names of the saved
/// package. A part that no relationship leads to is a candidate too: the plan drops it.
/// </param>
/// <param name="Kind">The kind of the part, which tells masters, layouts and slides apart for the save-time invariants and tells binary parts from XML.</param>
internal sealed record PartPlanEntry(PlannedPart Part, PartKind Kind)
{
    /// <summary>
    /// Gets the canonical element ref of the model element that the part is written from (<c>slide:257</c>, <c>master:2147483649</c>; spec 38 section 4),
    /// or <see langword="null"/> for a part that has no element of its own. Invariant failures name it; without one they name the part.
    /// </summary>
    public string? ElementRef { get; init; }

    /// <summary>Gets the name of the part in the saved package.</summary>
    public PartName Name => Part.Name;

    /// <summary>
    /// Gets a value indicating whether the part is a blob: its row of the part table is binary (a media file, an OLE object, an embedded package, a
    /// font), so its bytes come from the blob store and are streamed, never held (FR-PPTX-072).
    /// </summary>
    public bool IsBlob => PptxPartTable.Get(Kind).Payload == PartPayload.Binary;
}

/// <summary>A relationship that the plan dropped because its internal target is not a part of the save.</summary>
/// <param name="Owner">The part that owned the relationship, or <c>default</c> for a package relationship.</param>
/// <param name="Id">The identifier of the relationship.</param>
/// <param name="Target">The name of the part it led to.</param>
internal readonly record struct DroppedRelationship(PartName Owner, string Id, PartName Target);

/// <summary>
/// The plan of a PPTX-family save: the parts that are written, the parts that are not, what is copied from the source and what is written from the model,
/// and the order of the entries (spec 21 section 3.3 steps 1 and 2; FR-PPTX-069, FR-PPTX-074).
/// </summary>
/// <remarks>
/// <para>
/// <b>Orphans (FR-PPTX-069).</b> <see cref="Build"/> keeps the parts that a path of internal relationships leads to from the package relationships and
/// drops every other candidate: a slide that was removed with its notes slide and with the images that only it used, a part that nothing refers to any
/// more. A dropped part is neither written nor copied, and a blob part, which is a part like another, is dropped the same way, so a blob that no
/// relationship refers to is never opened, let alone written. The relationships of the parts that are kept are reduced the same way: a relationship
/// whose internal target is not a candidate at all is dropped and listed in <see cref="DroppedRelationships"/>, so no relationships part names a part
/// that the archive does not hold (section 6.1 does the same on load, PS2104). External relationships and internal ones that never resolved are kept as
/// they are. Reachability is a path from the package relationships and nothing else, so a notes slide that points back to its slide does not keep a
/// removed slide alive.
/// </para>
/// <para>
/// <b>Invariants (FR-PPTX-074, INV-DOM-1, INV-DOM-3).</b> The invariants are checked on the parts that are kept, so that an orphan, which is not saved,
/// cannot fail the save: the plan needs a presentation part and at least one slide master, every master needs at least one layout and every slide needs a
/// layout, found as a relationship to a part of the kind <see cref="PartKind.SlideLayout"/>. The first violation, in the order of the candidates,
/// throws <see cref="InvalidOperationException"/> naming the element ref (<c>deck</c> when no element exists), before any entry is written.
/// </para>
/// <para>
/// <b>Assembly.</b> The parts that are kept go to <see cref="DirtyPartPlanner"/>, which decides copy or write for every entry (section 6.6), and to
/// <see cref="ZipEntryOrderer"/>, which orders the entries (section 6.7). A dropped part counts as removed from the package: the content types are
/// written again, because the set of parts changed. The plan depends only on its inputs (NFR-ARC-001).
/// </para>
/// </remarks>
internal sealed class PartPlan
{
    /// <summary>The element ref of the presentation, which names a violation that has no element of its own.</summary>
    internal const string DeckRef = "deck";

    private readonly Dictionary<PartName, PartPlanEntry> _byName;

    private PartPlan(
        ImmutableArray<PartPlanEntry> entries,
        Dictionary<PartName, PartPlanEntry> byName,
        ImmutableArray<PartName> droppedParts,
        ImmutableArray<DroppedRelationship> droppedRelationships,
        ImmutableArray<Relationship> packageRelationships,
        PartName mainPart,
        DirtyPartPlan dirty,
        ImmutableArray<ZipEntryPlan> order)
    {
        Entries = entries;
        _byName = byName;
        DroppedParts = droppedParts;
        DroppedRelationships = droppedRelationships;
        PackageRelationships = packageRelationships;
        MainPart = mainPart;
        Dirty = dirty;
        Order = order;
    }

    /// <summary>Gets the parts that the save writes, in the order the candidates were given.</summary>
    public ImmutableArray<PartPlanEntry> Entries { get; }

    /// <summary>Gets the candidates that no relationship path from the package relationships reaches, in the order the candidates were given: not written.</summary>
    public ImmutableArray<PartName> DroppedParts { get; }

    /// <summary>Gets the relationships that were dropped because their internal target is not a candidate, in the order of the plan (the package relationships first).</summary>
    public ImmutableArray<DroppedRelationship> DroppedRelationships { get; }

    /// <summary>Gets the package relationships that the save writes, in the order given, without the dropped ones.</summary>
    public ImmutableArray<Relationship> PackageRelationships { get; }

    /// <summary>Gets the main part, the first target of the package relationships that is a presentation part.</summary>
    public PartName MainPart { get; }

    /// <summary>Gets the conformance class of the package, which decides the relationship types in its relationships parts.</summary>
    public OoxmlConformance Conformance { get; private init; }

    /// <summary>Gets the decision for every entry of the archive: copied verbatim from the source or written from the model.</summary>
    public DirtyPartPlan Dirty { get; }

    /// <summary>Gets the entries of the archive in the order in which they are written (section 6.7).</summary>
    public ImmutableArray<ZipEntryPlan> Order { get; }

    /// <summary>Gets the entry of a part that the save writes.</summary>
    /// <param name="name">The name of the part in the saved package.</param>
    /// <param name="entry">The entry, when the part is written.</param>
    /// <returns><see langword="true"/> when the part is part of the plan.</returns>
    public bool TryGetEntry(PartName name, out PartPlanEntry? entry)
    {
        return _byName.TryGetValue(name, out entry);
    }

    /// <summary>Assembles the plan of a save.</summary>
    /// <param name="source">What the presentation was loaded from, or <see langword="null"/> for a presentation that was not loaded from a package.</param>
    /// <param name="candidates">The parts the model and the writers would write, each once, reachable or not.</param>
    /// <param name="packageRelationships">The package relationships the save writes, internal targets resolved to the names of the saved package.</param>
    /// <param name="options">The options of the save.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="candidates"/> is <see langword="null"/> or holds <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A part name is <c>default</c> or names a relationships part, two candidates have one name, a candidate's relationships are not initialized,
    /// or <paramref name="packageRelationships"/> is not initialized; <see cref="DirtyPartPlanner.Plan"/> rejects the rest.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The presentation to save violates a save-time invariant (FR-PPTX-074): it has no presentation part or no slide master, a master has no layout, or a
    /// slide has no layout. The message names the element ref.
    /// </exception>
    public static PartPlan Build(
        SourcePartTracker? source,
        IReadOnlyList<PartPlanEntry> candidates,
        ImmutableArray<Relationship> packageRelationships,
        DirtyPartPlanOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (packageRelationships.IsDefault)
        {
            throw new ArgumentException("The package relationships are not initialized.", nameof(packageRelationships));
        }

        var candidatesByName = new Dictionary<PartName, PartPlanEntry>(candidates.Count);
        foreach (PartPlanEntry candidate in candidates)
        {
            ArgumentNullException.ThrowIfNull(candidate, nameof(candidates));
            PartName name = candidate.Part.Name;
            if (name == default || name.IsRelationshipsPart)
            {
                throw new ArgumentException("A planned part name is default or names a relationships part.", nameof(candidates));
            }

            if (candidate.Part.Relationships.IsDefault)
            {
                throw new ArgumentException("The relationships of the part " + name.Value + " are not initialized.", nameof(candidates));
            }

            if (!candidatesByName.TryAdd(name, candidate))
            {
                throw new ArgumentException("The part " + name.Value + " is planned twice.", nameof(candidates));
            }
        }

        ImmutableArray<DroppedRelationship>.Builder droppedRelationships = ImmutableArray.CreateBuilder<DroppedRelationship>();
        ImmutableArray<Relationship> package = Reduce(default, packageRelationships, candidatesByName, droppedRelationships);
        HashSet<PartName> reachable = FindReachable(package, candidatesByName);

        var kept = new Dictionary<PartName, PartPlanEntry>(reachable.Count);
        ImmutableArray<PartPlanEntry>.Builder entries = ImmutableArray.CreateBuilder<PartPlanEntry>(reachable.Count);
        ImmutableArray<PartName>.Builder dropped = ImmutableArray.CreateBuilder<PartName>();
        foreach (PartPlanEntry candidate in candidates)
        {
            PartName name = candidate.Part.Name;
            if (!reachable.Contains(name))
            {
                dropped.Add(name);
                continue;
            }

            ImmutableArray<Relationship> relationships = Reduce(name, candidate.Part.Relationships, candidatesByName, droppedRelationships);
            PartPlanEntry entry = relationships.Length == candidate.Part.Relationships.Length
                ? candidate
                : candidate with { Part = candidate.Part with { Relationships = relationships } };
            kept.Add(name, entry);
            entries.Add(entry);
        }

        ImmutableArray<PartPlanEntry> keptEntries = entries.ToImmutable();
        PartName mainPart = CheckInvariants(keptEntries, kept, package);

        var planned = new List<PlannedPart>(keptEntries.Length);
        var ordering = new List<ZipOrderPart>(keptEntries.Length);
        foreach (PartPlanEntry entry in keptEntries)
        {
            planned.Add(entry.Part);
            ordering.Add(new ZipOrderPart(entry.Name, TargetsOf(entry.Part.Relationships), !entry.Part.Relationships.IsEmpty));
        }

        DirtyPartPlan dirty = DirtyPartPlanner.Plan(source, planned, package, options);
        ImmutableArray<ZipEntryPlan> order = ZipEntryOrderer.Order(mainPart, TargetsOf(package), !package.IsEmpty, ordering);
        return new PartPlan(keptEntries, kept, dropped.ToImmutable(), droppedRelationships.ToImmutable(), package, mainPart, dirty, order)
        {
            Conformance = options.Conformance == OoxmlConformance.AsLoaded ? source?.Conformance ?? OoxmlConformance.Transitional : options.Conformance,
        };
    }

    // Drops the internal relationships that lead to a part that is not a candidate; the relative order of the others is kept.
    private static ImmutableArray<Relationship> Reduce(
        PartName owner,
        ImmutableArray<Relationship> relationships,
        Dictionary<PartName, PartPlanEntry> candidates,
        ImmutableArray<DroppedRelationship>.Builder dropped)
    {
        ImmutableArray<Relationship>.Builder? kept = null;
        for (int i = 0; i < relationships.Length; i++)
        {
            Relationship relationship = relationships[i];
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target && !candidates.ContainsKey(target))
            {
                dropped.Add(new DroppedRelationship(owner, relationship.Id, target));
                kept ??= relationships.ToBuilder();
                kept.Remove(relationship);
            }
        }

        return kept is null ? relationships : kept.ToImmutable();
    }

    // Breadth first from the package relationships along the internal relationships of the candidates; every part once.
    private static HashSet<PartName> FindReachable(ImmutableArray<Relationship> package, Dictionary<PartName, PartPlanEntry> candidates)
    {
        var reachable = new HashSet<PartName>();
        var queue = new Queue<PartName>();
        Enqueue(package, candidates, reachable, queue);
        while (queue.Count > 0)
        {
            Enqueue(candidates[queue.Dequeue()].Part.Relationships, candidates, reachable, queue);
        }

        return reachable;
    }

    private static void Enqueue(ImmutableArray<Relationship> relationships, Dictionary<PartName, PartPlanEntry> candidates, HashSet<PartName> reachable, Queue<PartName> queue)
    {
        foreach (Relationship relationship in relationships)
        {
            if (relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } target
                && candidates.ContainsKey(target)
                && reachable.Add(target))
            {
                queue.Enqueue(target);
            }
        }
    }

    // The targets of the internal relationships, in the order in which a relationships part is written (ascending identifiers).
    private static ImmutableArray<PartName> TargetsOf(ImmutableArray<Relationship> relationships)
    {
        ImmutableArray<PartName>.Builder targets = ImmutableArray.CreateBuilder<PartName>(relationships.Length);
        foreach (Relationship relationship in RelationshipPartWriter.Sort(relationships))
        {
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target)
            {
                targets.Add(target);
            }
        }

        return targets.ToImmutable();
    }

    // INV-DOM-1 (a slide has a layout) and INV-DOM-3 (a master, and layouts under every master), plus the presentation part itself.
    private static PartName CheckInvariants(ImmutableArray<PartPlanEntry> entries, Dictionary<PartName, PartPlanEntry> kept, ImmutableArray<Relationship> package)
    {
        PartName? main = null;
        foreach (Relationship relationship in package)
        {
            if (relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } target
                && kept.TryGetValue(target, out PartPlanEntry? entry)
                && entry.Kind == PartKind.Presentation)
            {
                main = target;
                break;
            }
        }

        if (main is not { } mainPart)
        {
            throw new InvalidOperationException("Cannot save " + DeckRef + ": the package has no presentation part, so there is no presentation to write.");
        }

        bool hasMaster = false;
        foreach (PartPlanEntry entry in entries)
        {
            if (entry.Kind == PartKind.SlideMaster)
            {
                hasMaster = true;
                if (!RelatesTo(entry, kept, PartKind.SlideLayout))
                {
                    throw new InvalidOperationException("Cannot save " + Describe(entry) + ": a slide master needs at least one slide layout (INV-DOM-3).");
                }
            }
        }

        if (!hasMaster)
        {
            throw new InvalidOperationException("Cannot save " + DeckRef + ": a presentation needs at least one slide master (INV-DOM-3).");
        }

        foreach (PartPlanEntry entry in entries)
        {
            if (entry.Kind == PartKind.Slide && !RelatesTo(entry, kept, PartKind.SlideLayout))
            {
                throw new InvalidOperationException("Cannot save " + Describe(entry) + ": a slide needs a slide layout (INV-DOM-1).");
            }
        }

        return mainPart;
    }

    private static bool RelatesTo(PartPlanEntry entry, Dictionary<PartName, PartPlanEntry> kept, PartKind kind)
    {
        foreach (Relationship relationship in entry.Part.Relationships)
        {
            if (relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } target
                && kept.TryGetValue(target, out PartPlanEntry? other)
                && other.Kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    private static string Describe(PartPlanEntry entry)
    {
        return entry.ElementRef ?? entry.Name.Value;
    }
}
