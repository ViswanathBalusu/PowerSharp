// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>Why an entry of the archive is written from the model instead of copied from the source (spec 21 section 6.6).</summary>
/// <remarks>When several conditions fail, the reason is the first in the order of the members, which is the order of section 6.6.</remarks>
internal enum RewriteReason
{
    /// <summary>The entry is copied verbatim.</summary>
    None = 0,

    /// <summary>The entry has no source: a new part, a presentation that was not loaded, or a source without the entry.</summary>
    NewPart,

    /// <summary><c>ForceRewrite</c> is set (FR-ARC-050).</summary>
    ForceRewrite,

    /// <summary>The conformance class of the save changes the namespaces or the form of the part (section 6.9).</summary>
    ConformanceChanged,

    /// <summary>The content type of the part changes, for example the main part of another variant.</summary>
    ContentTypeChanged,

    /// <summary>A node read from the part changed since the load, or the part was marked dirty (<see cref="SourcePartTracker"/>).</summary>
    ModelChanged,

    /// <summary>Derived content of the part changed (<see cref="PlannedPart.ContentChanged"/>).</summary>
    DerivedContentChanged,

    /// <summary>A relationship was added or removed, or changed its type, mode, external target or target part.</summary>
    RelationshipsChanged,

    /// <summary>The part that a relationship targets was renamed.</summary>
    RelationshipTargetRenamed,

    /// <summary>The content names a part that was renamed (<see cref="PlannedPart.NameDependencies"/>), or, for the content types, the set of parts or content types changed.</summary>
    DependsOnRenamedPart,

    /// <summary>A relationships part whose part is written from the model.</summary>
    PartRewritten,

    /// <summary>A relationships part whose part moves to another folder, so that its relative targets change.</summary>
    FolderChanged,

    /// <summary>The source entry cannot be copied: the source is flat OPC, or the entry is not one ZIP entry of the source.</summary>
    NoSourceEntry,
}

/// <summary>The decision for one entry of the archive.</summary>
/// <param name="Reason">Why the entry is written from the model, or <see cref="RewriteReason.None"/> when it is copied.</param>
/// <param name="SourceItemName">The ZIP item name of the entry in the source package when it is copied, or <see langword="null"/>.</param>
internal readonly record struct EntryDecision(RewriteReason Reason, string? SourceItemName)
{
    /// <summary>Gets a value indicating whether the entry is copied verbatim, with its compressed bytes, method, CRC-32 and sizes (FR-PPTX-067).</summary>
    public bool IsVerbatim => Reason == RewriteReason.None;

    internal static EntryDecision Verbatim(string sourceItemName)
    {
        return new EntryDecision(RewriteReason.None, sourceItemName);
    }

    internal static EntryDecision Rewrite(RewriteReason reason)
    {
        return new EntryDecision(reason, null);
    }
}

/// <summary>A part that the save writes, as the planner needs to know it.</summary>
/// <param name="Name">The name of the part in the saved package (section 6.4); never a relationships part.</param>
/// <param name="ContentType">The content type the part is written with.</param>
/// <param name="Relationships">The relationships the part is written with, internal targets resolved to the names of the saved package.</param>
internal sealed record PlannedPart(PartName Name, string ContentType, ImmutableArray<Relationship> Relationships)
{
    /// <summary>Gets the name of the source part that the part was read from, or <see langword="null"/> for a new part.</summary>
    public PartName? Source { get; init; }

    /// <summary>Gets a value indicating whether the writer knows that derived content of the part changed (a regenerated thumbnail, for example).</summary>
    public bool ContentChanged { get; init; }

    /// <summary>Gets the source names of the parts whose names the content of the part spells out other than through its relationships.</summary>
    public ImmutableArray<PartName> NameDependencies { get; init; } = [];
}

/// <summary>The options of the save that the planner reads (spec 21 section 3.4).</summary>
/// <param name="Conformance">The conformance class of the save; <see cref="OoxmlConformance.AsLoaded"/> keeps the class of the source.</param>
/// <param name="ForceRewrite">Writes every entry from the model (FR-ARC-050).</param>
internal readonly record struct DirtyPartPlanOptions(OoxmlConformance Conformance = OoxmlConformance.AsLoaded, bool ForceRewrite = false);

/// <summary>The decisions for a part and its relationships part.</summary>
/// <param name="Part">The part.</param>
/// <param name="Content">The decision for the part.</param>
/// <param name="Relationships">The decision for the relationships part, or <see langword="null"/> when the part is written without relationships.</param>
internal sealed record PartDecision(PlannedPart Part, EntryDecision Content, EntryDecision? Relationships);

/// <summary>What a save copies verbatim and what it writes from the model (spec 21 section 6.6).</summary>
internal sealed class DirtyPartPlan
{
    private readonly Dictionary<PartName, PartDecision> _byName;

    internal DirtyPartPlan(EntryDecision contentTypes, EntryDecision packageRelationships, ImmutableArray<PartDecision> parts)
    {
        ContentTypes = contentTypes;
        PackageRelationships = packageRelationships;
        Parts = parts;
        _byName = new Dictionary<PartName, PartDecision>(parts.Length);
        foreach (PartDecision decision in parts)
        {
            _byName.Add(decision.Part.Name, decision);
        }
    }

    /// <summary>Gets the decision for <c>[Content_Types].xml</c>.</summary>
    public EntryDecision ContentTypes { get; }

    /// <summary>Gets the decision for <c>_rels/.rels</c>.</summary>
    public EntryDecision PackageRelationships { get; }

    /// <summary>Gets the decisions for the parts, in the order the parts were given.</summary>
    public ImmutableArray<PartDecision> Parts { get; }

    /// <summary>Gets the decisions for a part of the saved package.</summary>
    /// <param name="name">The name of the part in the saved package.</param>
    /// <param name="decision">The decisions, when the part is planned.</param>
    /// <returns><see langword="true"/> when the part is planned.</returns>
    public bool TryGetPart(PartName name, out PartDecision? decision)
    {
        return _byName.TryGetValue(name, out decision);
    }

    /// <summary>Gets the decision for an entry of the archive in the order of <see cref="ZipEntryOrderer"/>.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentException">The entry names a part that is not planned, or the relationships of a part that is planned without relationships.</exception>
    public EntryDecision GetDecision(ZipEntryPlan entry)
    {
        switch (entry.Kind)
        {
            case ZipEntryKind.ContentTypes:
                return ContentTypes;
            case ZipEntryKind.PackageRelationships:
                return PackageRelationships;
        }

        if (!_byName.TryGetValue(entry.Part, out PartDecision? decision))
        {
            throw new ArgumentException("The entry " + entry.ItemName + " names a part that is not planned.", nameof(entry));
        }

        if (entry.Kind == ZipEntryKind.Part)
        {
            return decision.Content;
        }

        return decision.Relationships
            ?? throw new ArgumentException("The part " + entry.Part.Value + " is planned without relationships.", nameof(entry));
    }
}

/// <summary>
/// Decides which entries of a save are copied verbatim from the source package and which are written from the model (spec 21 section 6.6,
/// FR-PPTX-067, FR-PPTX-068).
/// </summary>
/// <remarks>
/// <para>A loaded part is copied verbatim only when all of these hold, checked in this order (the first that fails is the <see cref="RewriteReason"/>):</para>
/// <list type="number">
/// <item><description>it has a source part (<see cref="PlannedPart.Source"/>) that is registered;</description></item>
/// <item><description><c>ForceRewrite</c> is off;</description></item>
/// <item><description>the conformance class does not change the part: an XML part (a content type <c>…/xml</c> or <c>…+xml</c>) is rewritten whenever the class
/// of the save differs from the class it was read in, because Strict changes its namespaces and the first edition its value forms (section 6.9); a binary part
/// is not affected;</description></item>
/// <item><description>its content type is unchanged (the variant of the main part);</description></item>
/// <item><description>no node read from it changed and it was not marked (<see cref="SourcePartTracker.IsDirty"/>), and the writer reports no derived change;</description></item>
/// <item><description>its relationship set is unchanged: the same identifiers with the same types, modes, external targets and fragments, and every internal target
/// names the part it named in the source; a target whose part was renamed is <see cref="RewriteReason.RelationshipTargetRenamed"/>;</description></item>
/// <item><description>no part whose name its content spells out was renamed (<see cref="PlannedPart.NameDependencies"/>);</description></item>
/// <item><description>the source holds it as one ZIP entry that can be copied.</description></item>
/// </list>
/// <para>
/// A renamed part whose content is unchanged is copied under its new name. Its relationships part is copied verbatim under the same conditions, and also
/// only when the part stays in its folder (the relative targets would change otherwise), the relationship types keep their form (Strict and the other
/// classes write different types, so crossing that line rewrites every relationships part) and the source has the relationships part as one entry.
/// </para>
/// <para>
/// Derived content (section 6.6): the main part is dirty whenever the slide, master, section or custom show lists change, which the tracker records
/// because those lists report their changes with the presentation as the scope; <c>[Content_Types].xml</c> is copied only when the saved package has
/// exactly the parts of the source package (unreachable parts included, because the source declares them), each with its content type, and the same
/// relationships parts; <c>_rels/.rels</c> is compared like the relationships part of a part, so that a package-level part that is added, removed or
/// renamed rewrites it.
/// </para>
/// <para>The plan depends only on its inputs (NFR-ARC-001).</para>
/// </remarks>
internal static class DirtyPartPlanner
{
    /// <summary>Plans a save.</summary>
    /// <param name="source">What the presentation was loaded from, or <see langword="null"/> for a presentation that was not loaded from a package.</param>
    /// <param name="parts">The parts the save writes, each once.</param>
    /// <param name="packageRelationships">The package relationships the save writes, internal targets resolved to the names of the saved package.</param>
    /// <param name="options">The options of the save.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> is <see langword="null"/> or holds <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A part name is <c>default</c> or names a relationships part, two parts have one name, two parts have one source, a part's relationships are not
    /// initialized, <paramref name="packageRelationships"/> is not initialized, or the conformance class is not a member.
    /// </exception>
    public static DirtyPartPlan Plan(
        SourcePartTracker? source,
        IReadOnlyList<PlannedPart> parts,
        ImmutableArray<Relationship> packageRelationships,
        DirtyPartPlanOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (packageRelationships.IsDefault)
        {
            throw new ArgumentException("The package relationships are not initialized.", nameof(packageRelationships));
        }

        if (!Enum.IsDefined(options.Conformance))
        {
            throw new ArgumentException("The conformance class is not a member of OoxmlConformance.", nameof(options));
        }

        var context = new Context(source, parts, options);
        ImmutableArray<PartDecision>.Builder decisions = ImmutableArray.CreateBuilder<PartDecision>(parts.Count);
        foreach (PlannedPart part in parts)
        {
            EntryDecision content = context.DecidePart(part);
            EntryDecision? relationships = part.Relationships.IsEmpty ? null : context.DecideRelationships(part, content);
            decisions.Add(new PartDecision(part, content, relationships));
        }

        return new DirtyPartPlan(context.DecideContentTypes(), context.DecidePackageRelationships(packageRelationships), decisions.MoveToImmutable());
    }

    /// <summary>Tells whether a content type is that of an XML part: the subtype <c>xml</c> or a subtype ending in <c>+xml</c> (RFC 7303), ignoring case.</summary>
    /// <param name="contentType">The content type.</param>
    /// <returns><see langword="true"/> for an XML content type.</returns>
    internal static bool IsXmlContentType(string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        if (!ContentType.TryParse(contentType, out ContentType parsed))
        {
            return false;
        }

        return string.Equals(parsed.Subtype, "xml", StringComparison.OrdinalIgnoreCase)
            || parsed.Subtype.EndsWith("+xml", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Compares two content types as media types (FR-PKG-135); text that is not a media type is compared ignoring case.</summary>
    internal static bool SameContentType(string left, string right)
    {
        if (ContentType.TryParse(left, out ContentType l) && ContentType.TryParse(right, out ContentType r))
        {
            return l.Equals(r);
        }

        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static string Folder(PartName name)
    {
        string value = name.Value;
        return value[..(value.LastIndexOf('/') + 1)];
    }

    private sealed class Context
    {
        private readonly SourcePartTracker? _source;
        private readonly IReadOnlyList<PlannedPart> _parts;
        private readonly bool _force;
        private readonly bool _formChanges;
        private readonly bool _typesChange;

        // The name in the saved package of every source part that is written.
        private readonly Dictionary<PartName, PartName> _newNames = [];

        public Context(SourcePartTracker? source, IReadOnlyList<PlannedPart> parts, DirtyPartPlanOptions options)
        {
            _source = source;
            _parts = parts;
            _force = options.ForceRewrite;
            OoxmlConformance loaded = source?.Conformance ?? OoxmlConformance.Transitional;
            OoxmlConformance saved = options.Conformance == OoxmlConformance.AsLoaded ? loaded : options.Conformance;
            _formChanges = saved != loaded;
            _typesChange = (saved == OoxmlConformance.Strict) != (loaded == OoxmlConformance.Strict);

            var names = new HashSet<PartName>();
            foreach (PlannedPart part in parts)
            {
                ArgumentNullException.ThrowIfNull(part, nameof(parts));
                if (part.Name == default || part.Name.IsRelationshipsPart)
                {
                    throw new ArgumentException("A planned part name is default or names a relationships part.", nameof(parts));
                }

                if (part.Relationships.IsDefault || part.NameDependencies.IsDefault)
                {
                    throw new ArgumentException("The relationships or name dependencies of the part " + part.Name.Value + " are not initialized.", nameof(parts));
                }

                if (!names.Add(part.Name))
                {
                    throw new ArgumentException("The part " + part.Name.Value + " is planned twice.", nameof(parts));
                }

                if (part.Source is { } from && !_newNames.TryAdd(from, part.Name))
                {
                    throw new ArgumentException("Two planned parts come from the source part " + from.Value + ".", nameof(parts));
                }
            }
        }

        public EntryDecision DecidePart(PlannedPart part)
        {
            if (_source is null || part.Source is not { } from || !_source.TryGetPart(from, out SourcePart? original) || original is null)
            {
                return EntryDecision.Rewrite(RewriteReason.NewPart);
            }

            if (_force)
            {
                return EntryDecision.Rewrite(RewriteReason.ForceRewrite);
            }

            if (_formChanges && IsXmlContentType(part.ContentType))
            {
                return EntryDecision.Rewrite(RewriteReason.ConformanceChanged);
            }

            if (!SameContentType(original.ContentType, part.ContentType))
            {
                return EntryDecision.Rewrite(RewriteReason.ContentTypeChanged);
            }

            if (_source.IsDirty(from))
            {
                return EntryDecision.Rewrite(RewriteReason.ModelChanged);
            }

            if (part.ContentChanged)
            {
                return EntryDecision.Rewrite(RewriteReason.DerivedContentChanged);
            }

            RewriteReason relationships = CompareRelationships(original.Relationships, part.Relationships);
            if (relationships != RewriteReason.None)
            {
                return EntryDecision.Rewrite(relationships);
            }

            foreach (PartName dependency in part.NameDependencies)
            {
                if (!_newNames.TryGetValue(dependency, out PartName renamed) || renamed != dependency)
                {
                    return EntryDecision.Rewrite(RewriteReason.DependsOnRenamedPart);
                }
            }

            return original.CanCopy
                ? EntryDecision.Verbatim(from.ToZipItemName())
                : EntryDecision.Rewrite(RewriteReason.NoSourceEntry);
        }

        public EntryDecision DecideRelationships(PlannedPart part, EntryDecision content)
        {
            if (!content.IsVerbatim)
            {
                return EntryDecision.Rewrite(content.Reason == RewriteReason.NewPart ? RewriteReason.NewPart : RewriteReason.PartRewritten);
            }

            PartName from = part.Source!.Value;
            if (_typesChange)
            {
                return EntryDecision.Rewrite(RewriteReason.ConformanceChanged);
            }

            if (!string.Equals(Folder(from), Folder(part.Name), StringComparison.OrdinalIgnoreCase))
            {
                return EntryDecision.Rewrite(RewriteReason.FolderChanged);
            }

            _ = _source!.TryGetPart(from, out SourcePart? original);
            return original is { HasRelationshipsPart: true, CanCopyRelationshipsPart: true }
                ? EntryDecision.Verbatim(RelationshipPartWriter.GetItemName(from))
                : EntryDecision.Rewrite(RewriteReason.NoSourceEntry);
        }

        public EntryDecision DecidePackageRelationships(ImmutableArray<Relationship> relationships)
        {
            if (_source is null)
            {
                return EntryDecision.Rewrite(RewriteReason.NewPart);
            }

            if (_force)
            {
                return EntryDecision.Rewrite(RewriteReason.ForceRewrite);
            }

            if (_typesChange)
            {
                return EntryDecision.Rewrite(RewriteReason.ConformanceChanged);
            }

            RewriteReason reason = CompareRelationships(_source.PackageRelationships, relationships);
            if (reason != RewriteReason.None)
            {
                return EntryDecision.Rewrite(reason);
            }

            return _source.CanCopyPackageRelationships && !_source.PackageRelationships.IsEmpty
                ? EntryDecision.Verbatim(RelationshipPartWriter.GetItemName(null))
                : EntryDecision.Rewrite(RewriteReason.NoSourceEntry);
        }

        public EntryDecision DecideContentTypes()
        {
            if (_source is null)
            {
                return EntryDecision.Rewrite(RewriteReason.NewPart);
            }

            if (_force)
            {
                return EntryDecision.Rewrite(RewriteReason.ForceRewrite);
            }

            int sourceCount = 0;
            foreach (SourcePart original in _source.Parts)
            {
                sourceCount++;
                if (!_newNames.TryGetValue(original.Name, out PartName name) || name != original.Name)
                {
                    return EntryDecision.Rewrite(RewriteReason.DependsOnRenamedPart);
                }
            }

            if (sourceCount != _parts.Count)
            {
                return EntryDecision.Rewrite(RewriteReason.DependsOnRenamedPart);
            }

            foreach (PlannedPart part in _parts)
            {
                // Every planned part has a registered source of the same name here: the counts agree and every source part is planned under its name.
                _ = _source.TryGetPart(part.Name, out SourcePart? original);
                if (!SameContentType(original!.ContentType, part.ContentType))
                {
                    return EntryDecision.Rewrite(RewriteReason.ContentTypeChanged);
                }

                if (original.HasRelationshipsPart == part.Relationships.IsEmpty)
                {
                    return EntryDecision.Rewrite(RewriteReason.DependsOnRenamedPart);
                }
            }

            return _source.CanCopyContentTypes
                ? EntryDecision.Verbatim(ZipEntryOrderer.ContentTypesItemName)
                : EntryDecision.Rewrite(RewriteReason.NoSourceEntry);
        }

        private RewriteReason CompareRelationships(ImmutableArray<Relationship> original, ImmutableArray<Relationship> planned)
        {
            if (original.Length != planned.Length)
            {
                return RewriteReason.RelationshipsChanged;
            }

            var byId = new Dictionary<string, Relationship>(original.Length, StringComparer.Ordinal);
            foreach (Relationship relationship in original)
            {
                if (!byId.TryAdd(relationship.Id, relationship))
                {
                    // Two relationships with one identifier cannot be told apart; write the part from the model.
                    return RewriteReason.RelationshipsChanged;
                }
            }

            bool renamed = false;
            foreach (Relationship relationship in planned)
            {
                if (!byId.Remove(relationship.Id, out Relationship? before)
                    || !string.Equals(StrictNameTranslator.TranslateRelationshipType(before.Type), StrictNameTranslator.TranslateRelationshipType(relationship.Type), StringComparison.Ordinal)
                    || before.TargetMode != relationship.TargetMode)
                {
                    return RewriteReason.RelationshipsChanged;
                }

                if (relationship.TargetMode == TargetMode.External || before.ResolvedTarget is not { } oldTarget || relationship.ResolvedTarget is not { } newTarget)
                {
                    // External targets, and internal ones that never resolved, are written as their text.
                    if (!string.Equals(before.Target, relationship.Target, StringComparison.Ordinal)
                        || before.ResolvedTarget.HasValue != relationship.ResolvedTarget.HasValue)
                    {
                        return RewriteReason.RelationshipsChanged;
                    }

                    continue;
                }

                if (!string.Equals(before.Fragment, relationship.Fragment, StringComparison.Ordinal))
                {
                    return RewriteReason.RelationshipsChanged;
                }

                if (oldTarget != newTarget)
                {
                    if (_newNames.TryGetValue(oldTarget, out PartName moved) && moved == newTarget)
                    {
                        renamed = true;
                    }
                    else
                    {
                        return RewriteReason.RelationshipsChanged;
                    }
                }
            }

            return renamed ? RewriteReason.RelationshipTargetRenamed : RewriteReason.None;
        }
    }
}
