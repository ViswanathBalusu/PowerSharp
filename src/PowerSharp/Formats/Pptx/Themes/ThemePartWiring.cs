// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>A theme part or a theme override part that a load read into the model, as the save needs to know it.</summary>
/// <param name="Part">The name of the part in the source package.</param>
/// <param name="Relationships">
/// The relationships of the part as the source package has them, internal targets resolved to the names of the source package; the save keeps the ones that the content of the
/// part still refers to.
/// </param>
/// <param name="Shared">
/// <see langword="true"/> when an earlier owner was read from the same part: a part belongs to its first owner, and this owner is saved with a part of its own (INV-THM-1,
/// FR-THM-003).
/// </param>
internal sealed record LoadedThemePart(PartName Part, ImmutableArray<Relationship> Relationships, bool Shared);

/// <summary>
/// The theme parts and theme override parts that a load read, by the node that owns what was read (spec 08 sections 5.1 and 5.2): the memory of the load that
/// <see cref="ThemePartWiring.Plan"/> and <see cref="ThemeOverridePartMapper.Plan"/> read. The owner of a theme is its master (a master keeps its part when its theme is
/// replaced), the owner of an override is the override node. Nodes that were not read from a part are not in it.
/// </summary>
/// <remarks>The instance belongs to one load and one thread, like the presentation it describes.</remarks>
internal sealed class ThemePartSources
{
    private readonly Dictionary<ModelNode, LoadedThemePart> _byOwner = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PartName> _read = [];
    private readonly HashSet<PartName> _unusable = [];

    /// <summary>Gets the number of owners that were read from a part.</summary>
    public int Count => _byOwner.Count;

    /// <summary>Finds what an owner was read from.</summary>
    /// <param name="owner">A master (for its theme) or a theme override.</param>
    /// <param name="loaded">The part, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the owner was read from a part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    public bool TryGet(ModelNode owner, [NotNullWhen(true)] out LoadedThemePart? loaded)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return _byOwner.TryGetValue(owner, out loaded);
    }

    /// <summary>Tells whether a part was read into the model by some owner; the load treats a relationship to such a part as modelled.</summary>
    /// <param name="part">The name of the part in the source package.</param>
    /// <returns><see langword="true"/> when the part was read.</returns>
    public bool IsRead(PartName part)
    {
        return _read.Contains(part);
    }

    /// <summary>
    /// Tells whether a part could not be used: a theme or theme override part that is not well-formed or whose root is not the expected element. An unusable override part is
    /// preserved as it was read, and the load must treat the relationship to it as unmodelled (SR-THM-021, FR-PPTX-032).
    /// </summary>
    /// <param name="part">The name of the part in the source package.</param>
    /// <returns><see langword="true"/> when the part is unusable.</returns>
    public bool IsUnusable(PartName part)
    {
        return _unusable.Contains(part);
    }

    internal LoadedThemePart Record(ModelNode owner, PartName part, ImmutableArray<Relationship> relationships)
    {
        bool shared = !_read.Add(part);
        var loaded = new LoadedThemePart(part, relationships, shared);
        _byOwner[owner] = loaded;
        return loaded;
    }

    internal void RecordUnusable(PartName part)
    {
        _ = _unusable.Add(part);
    }
}

/// <summary>A master of a load with the part of its theme, for <see cref="ThemePartWiring.Read"/>.</summary>
/// <param name="Master">The slide master, the notes master or the handout master.</param>
/// <param name="MasterPart">The name of the part of the master, which names the master in diagnostics.</param>
/// <param name="ThemePart">The part of the theme that the master relates to (<see cref="Parts.SlideMasterPartReadResult.ThemePart"/>), or <see langword="null"/> when it has none.</param>
internal readonly record struct MasterThemeBinding(SlideBase Master, PartName MasterPart, PartGraphNode? ThemePart);

/// <summary>The theme parts of a save, one for every master (INV-THM-1), with what the save needs of them.</summary>
internal sealed class MasterThemePlan
{
    private readonly Dictionary<SlideBase, PartName> _byMaster;

    internal MasterThemePlan(ImmutableArray<CustomDataPartContent> parts, Dictionary<SlideBase, PartName> byMaster)
    {
        Parts = parts;
        _byMaster = byMaster;
    }

    /// <summary>Gets the planned theme parts in the order of the masters that were given, each with the writer of its content.</summary>
    public ImmutableArray<CustomDataPartContent> Parts { get; }

    /// <summary>Gets the name of the theme part of a master in the saved package, for the relationship of its part (<c>PlanRelationships</c> of the master mappers).</summary>
    /// <param name="master">The master.</param>
    /// <param name="themePart">The name of its theme part.</param>
    /// <returns><see langword="true"/> when the master is in the plan.</returns>
    public bool TryGetThemePart(SlideBase master, out PartName themePart)
    {
        ArgumentNullException.ThrowIfNull(master);
        return _byMaster.TryGetValue(master, out themePart);
    }
}

/// <summary>
/// Reads the theme part of every master of a load and plans the theme parts of a save: one theme for each slide master, the notes master and the handout master, with
/// no sharing (spec 08 sections 3.3 and 5.1, FR-THM-003, INV-THM-1, FR-PPTX-134, FR-PPTX-136).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> reads the theme part of each master with <see cref="ThemePartReader"/> and gives it to the master (<c>SlideMaster.Theme</c> and the
/// like store a copy that the master owns). A theme part that two masters relate to is read once for each of them, so each owns an independent theme, and the second and
/// later masters report <c>PS0810</c> (information) once for the part. A master without a theme part, and one whose part is not well-formed (<c>PS2103</c>) or has another
/// root element (<c>PS2108</c>), gets a copy of the default theme (<see cref="ThemeRepairs"/>) and reports <c>PS0801</c> (spec 21 section 6.10: "theme: default theme"). A part that cannot be used is remembered as
/// unusable (<see cref="ThemePartSources.IsUnusable"/>) and is not scanned again for a second master. The part is scanned to its end before it is read, so that a damaged part leaves
/// no half-read diagnostics behind.
/// </para>
/// <para>
/// <b>Saving.</b> <see cref="Plan"/> plans one part for each master, in the order of the masters given, which is the order that <c>Normalize</c> numbers themes in (spec 21
/// section 6.4: masters, the notes master, the handout master). A master whose theme was read keeps the name of its part and, while its theme is unchanged, the part is copied
/// verbatim (the planner decides from <see cref="PlannedPart.Source"/>); a master that shares its part with an earlier one, and a master that was not read from a part, gets the
/// next free <c>/ppt/theme/theme{n}.xml</c>. The relationships of a loaded theme part are kept for the identifiers that its content still refers to
/// (<see cref="ThemeRelationshipReferences"/>) and dropped otherwise. The master part relates to the planned theme part through the <c>PlanRelationships</c> of its mapper.
/// </para>
/// </remarks>
internal static class ThemePartWiring
{
    private static readonly string s_contentType = PptxPartTable.Get(PartKind.Theme).WriteContentType!;

    /// <summary>Reads the themes of the masters of a load and gives them to the masters.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="masters">The masters of the load in the order of the load (slide masters, the notes master, the handout master).</param>
    /// <param name="sources">What the load remembers about the theme parts; it receives one record for every theme that was read.</param>
    /// <param name="tracker">The tracker of the source parts, which registers each theme with its part, or <see langword="null"/>.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <param name="images">
    /// The image reader and the presentation of the load, or <see langword="null"/>. With it the load records where the relationships of each theme part lead (an image of a
    /// background fill, say), so that a copy of the theme that another master gets still names its pictures, and the pictures count as used by the master
    /// (<see cref="ThemeRelationshipWiring.Capture"/>); without it every identifier stays what the part had.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="tracker"/>, <paramref name="report"/> and <paramref name="images"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A master is not a slide master, a notes master or a handout master.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static void Read(
        PptxReadContext context,
        IReadOnlyList<MasterThemeBinding> masters,
        ThemePartSources sources,
        SourcePartTracker? tracker = null,
        LoadReportBuilder? report = null,
        ThemeImages? images = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentNullException.ThrowIfNull(sources);
        DiagnosticsReporter diagnostics = context.Scope.Diagnostics;
        foreach (MasterThemeBinding binding in masters)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            SlideBase master = binding.Master ?? throw new ArgumentException("A binding has no master.", nameof(masters));
            CheckMaster(master);
            var masterLocation = new DiagnosticLocation(PartName: binding.MasterPart.Value);
            if (binding.ThemePart is not { } node)
            {
                diagnostics.Report(DiagnosticDescriptors.ThemeMissing, masterLocation);
                _ = Assign(master, ThemeRepairs.CreateTheme());
                continue;
            }

            PartName name = node.Name;
            if (sources.IsUnusable(name))
            {
                diagnostics.Report(DiagnosticDescriptors.ThemeMissing, masterLocation);
                _ = Assign(master, ThemeRepairs.CreateTheme());
                continue;
            }

            Theme? theme = ReadTheme(context, node, report);
            if (theme is null)
            {
                sources.RecordUnusable(name);
                diagnostics.Report(DiagnosticDescriptors.ThemeMissing, masterLocation);
                _ = Assign(master, ThemeRepairs.CreateTheme());
                continue;
            }

            if (images is not null)
            {
                ThemeRelationshipWiring.Capture(ThemeNodes.Of(theme), node, images, sources);
            }

            Theme owned = Assign(master, theme);
            if (images is not null)
            {
                // The master may not be attached to the presentation yet; the images count as used from the moment it is.
                ThemeRelationshipTargets.Attach(images.Presentation, ThemeNodes.Of(owned));
            }
            ThemePartReader.CopyExtensionLayouts(theme, owned);
            LoadedThemePart loaded = sources.Record(master, name, [.. node.Part.Relationships]);
            if (loaded.Shared)
            {
                diagnostics.Report(DiagnosticDescriptors.ThemeShared, new DiagnosticLocation(PartName: name.Value), default, "PS0810 " + name.Value);
            }

            if (tracker is not null && tracker.TryGetPart(name, out _))
            {
                tracker.Register(owned, name);
            }
        }
    }

    /// <summary>
    /// Plans the theme part of every master of a save (INV-THM-1): the name, the relationships and the writer of the content of each, in the order of
    /// <paramref name="masters"/>.
    /// </summary>
    /// <param name="masters">The masters that the save writes: the slide masters in order, then the notes master, then the handout master, those that exist.</param>
    /// <param name="names">The names of the save; the loaded names are reserved in it already. New parts take the next free <c>/ppt/theme/theme{n}.xml</c>.</param>
    /// <param name="sources">What the load read, or <see langword="null"/> for a presentation that was not loaded from a package.</param>
    /// <param name="images">
    /// The writer of the image parts of the save, or <see langword="null"/>. With it a theme that came from another part (a copy that was assigned to this master, to the notes
    /// master, or from a master of another presentation) gets relationships of its own to its pictures, with the identifiers its payloads are written with
    /// (<see cref="ThemeRelationshipWiring.Plan"/>); without it, and for a theme that is saved with the part it was read from, the relationships of the loaded part are kept.
    /// </param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="masters"/> or <paramref name="names"/> is <see langword="null"/>, or <paramref name="masters"/> holds <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A master is not a slide master, a notes master or a handout master, or is listed twice.</exception>
    public static MasterThemePlan Plan(IReadOnlyList<SlideBase> masters, PartNameAllocator names, ThemePartSources? sources, ImagePartWriter? images = null)
    {
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentNullException.ThrowIfNull(names);

        // The names that the themes keep are taken before new ones are numbered, so that a new part never takes the number of a part that comes later.
        var seen = new HashSet<SlideBase>(ReferenceEqualityComparer.Instance);
        foreach (SlideBase master in masters)
        {
            ArgumentNullException.ThrowIfNull(master, nameof(masters));
            CheckMaster(master);
            if (!seen.Add(master))
            {
                throw new ArgumentException("A master is listed twice.", nameof(masters));
            }

            if (sources is not null && sources.TryGet(master, out LoadedThemePart? loaded) && !loaded.Shared)
            {
                _ = names.Reserve(loaded.Part);
            }
        }

        var byMaster = new Dictionary<SlideBase, PartName>(masters.Count, ReferenceEqualityComparer.Instance);
        ImmutableArray<CustomDataPartContent>.Builder planned = ImmutableArray.CreateBuilder<CustomDataPartContent>(masters.Count);
        foreach (SlideBase master in masters)
        {
            Theme theme = GetTheme(master);
            LoadedThemePart? found = null;
            _ = sources?.TryGet(master, out found);

            // A master that shares its part with an earlier one is saved with a part of its own, which keeps the relationships its content refers to.
            LoadedThemePart? owner = found is { Shared: false } ? found : null;
            PartName name = owner?.Part ?? names.Allocate(PartKind.Theme);
            ThemeRelationshipPlan relationships = ThemeRelationshipWiring.Plan(
                [.. ThemeNodes.Of(theme)],
                ThemeRelationshipReferences.Of(theme),
                found,
                sources,
                images,
                ((SlideBase)master).HomePresentation);
            var part = new PlannedPart(name, s_contentType, relationships.Relationships) { Source = relationships.KeepsSource ? owner?.Part : null };
            string partName = name.Value;
            Func<string, string?>? relationshipIds = relationships.RelationshipIds;
            planned.Add(new CustomDataPartContent(
                new PartPlanEntry(part, PartKind.Theme),
                (output, scope, conformance) => WritePart(theme, output, scope, partName, conformance, relationshipIds)));
            byMaster.Add(master, name);
        }

        return new MasterThemePlan(planned.MoveToImmutable(), byMaster);
    }

    /// <summary>Writes a theme part (spec 08 section 5.1).</summary>
    /// <param name="theme">The theme.</param>
    /// <param name="output">The stream of the part; it stays open.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part, for diagnostics.</param>
    /// <param name="conformance">The conformance class of the save; not <see cref="OoxmlConformance.AsLoaded"/>.</param>
    /// <param name="relationshipIds">Maps a relationship identifier as read to the identifier in the saved part, or gives <see langword="null"/> to keep it; <see langword="null"/> keeps every identifier.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="relationshipIds"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public static void WritePart(
        Theme theme,
        Stream output,
        OperationScope scope,
        string partName,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        Func<string, string?>? relationshipIds = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        ThemePartWriter.Write(writer, new PreservedXmlEmitter(scope), theme, relationshipIds);
    }

    /// <summary>Gets the theme that a master holds.</summary>
    /// <param name="master">A slide master, a notes master or a handout master.</param>
    /// <returns>Its theme.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="master"/> is not a master.</exception>
    internal static Theme GetTheme(SlideBase master)
    {
        ArgumentNullException.ThrowIfNull(master);
        return master switch
        {
            SlideMaster slideMaster => slideMaster.Theme,
            NotesMaster notesMaster => notesMaster.Theme,
            HandoutMaster handoutMaster => handoutMaster.Theme,
            _ => throw NotAMaster(),
        };
    }

    /// <summary>
    /// Keeps the relationships of a loaded part whose identifier the content of the part still refers to, in their order; the others are dropped, so that the part they led to
    /// is no longer reachable through this part (FR-PPTX-069). An internal relationship that never resolved is dropped too.
    /// </summary>
    /// <param name="relationships">The relationships as the source has them; <c>default</c> for a part that was not loaded.</param>
    /// <param name="referenced">The identifiers that the content refers to (<see cref="ThemeRelationshipReferences"/>).</param>
    /// <returns>The relationships, empty for a part that was not loaded.</returns>
    internal static ImmutableArray<Relationship> KeepReferenced(ImmutableArray<Relationship> relationships, HashSet<string> referenced)
    {
        ArgumentNullException.ThrowIfNull(referenced);
        if (relationships.IsDefaultOrEmpty || referenced.Count == 0)
        {
            return [];
        }

        ImmutableArray<Relationship>.Builder kept = ImmutableArray.CreateBuilder<Relationship>();
        foreach (Relationship relationship in relationships)
        {
            if (!referenced.Contains(relationship.Id))
            {
                continue;
            }

            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is null)
            {
                continue;
            }

            kept.Add(relationship);
        }

        return kept.ToImmutable();
    }

    /// <summary>Reads the whole of a part first, so that a part that is not well-formed is found before the model is touched, then reads it with <paramref name="read"/>.</summary>
    /// <typeparam name="T">The type that the read gives.</typeparam>
    /// <param name="context">The read context of the load.</param>
    /// <param name="node">The part.</param>
    /// <param name="read">The reader of the content; it gets a reader before the first node.</param>
    /// <param name="line">The line of the failure, when the part is not well-formed.</param>
    /// <param name="column">The position in the line of the failure.</param>
    /// <param name="wellFormed"><see langword="false"/> when the part is not well-formed.</param>
    /// <returns>What <paramref name="read"/> gave; <see langword="null"/> when the part is not well-formed or <paramref name="read"/> gave <see langword="null"/>.</returns>
    internal static T? ScanThenRead<T>(
        PptxReadContext context,
        PartGraphNode node,
        Func<PptxPartReader, T?> read,
        out int? line,
        out int? column,
        out bool wellFormed)
        where T : class
    {
        line = null;
        column = null;
        wellFormed = true;
        try
        {
            using (PptxPartReader scan = context.OpenPart(node.Part))
            {
                while (scan.Read())
                {
                }
            }

            using PptxPartReader reader = context.OpenPart(node.Part);
            return read(reader);
        }
        catch (XmlException exception)
        {
            wellFormed = false;
            line = exception.LineNumber > 0 ? exception.LineNumber : null;
            column = line is not null && exception.LinePosition > 0 ? exception.LinePosition : null;
            return null;
        }
    }

    private static Theme? ReadTheme(PptxReadContext context, PartGraphNode node, LoadReportBuilder? report)
    {
        Theme? theme = ScanThenRead(context, node, reader => ThemePartReader.Read(context, reader, report), out int? line, out int? column, out bool wellFormed);
        if (!wellFormed)
        {
            // Spec 21 section 6.10, PS2103: a theme that is not well-formed is replaced by the default theme.
            var location = new DiagnosticLocation(PartName: node.Name.Value, Line: line, Column: column);
            if (report is not null)
            {
                _ = report.Repairs.Report(DiagnosticDescriptors.PartUnreadable, node.Name.Value);
            }
            else
            {
                context.Scope.Diagnostics.Report(DiagnosticDescriptors.PartUnreadable, location);
            }
        }

        return theme;
    }

    private static Theme Assign(SlideBase master, Theme theme)
    {
        switch (master)
        {
            case SlideMaster slideMaster:
                slideMaster.Theme = theme;
                return slideMaster.Theme;
            case NotesMaster notesMaster:
                notesMaster.Theme = theme;
                return notesMaster.Theme;
            case HandoutMaster handoutMaster:
                handoutMaster.Theme = theme;
                return handoutMaster.Theme;
            default:
                throw NotAMaster();
        }
    }

    private static void CheckMaster(SlideBase master)
    {
        if (master is not (SlideMaster or NotesMaster or HandoutMaster))
        {
            throw NotAMaster();
        }
    }

    private static ArgumentException NotAMaster()
    {
        return new ArgumentException("Only a slide master, a notes master or a handout master has a theme.", "master");
    }
}
