// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Formats.Pptx.Fonts;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>A part other than a page that the presentation part relates to, for <see cref="PresentationPartWriter.PlanRelationships"/>.</summary>
/// <param name="Kind">The kind of the target part, which gives the relationship type and the place of a new relationship in the order of SR-PPTX-005.</param>
/// <param name="Target">The name of the target part in the saved package.</param>
internal readonly record struct PresentationPartTarget(PartKind Kind, PartName Target);

/// <summary>
/// The relationships of the presentation part that a save writes, with the identifiers that <see cref="PresentationPartWriter"/> writes in the ID lists, the custom
/// shows and the customer data (spec 21 section 6.5, SR-PPTX-005). <see cref="PresentationPartWriter.PlanRelationships"/> makes it.
/// </summary>
internal sealed class PresentationPartRelationships
{
    private readonly Dictionary<SlideBase, string> _pageIds;
    private readonly Dictionary<PartName, string> _targetIds;

    internal PresentationPartRelationships(
        PartName source,
        ImmutableArray<Relationship> relationships,
        Dictionary<SlideBase, string> pageIds,
        Dictionary<PartName, string> targetIds,
        CustomerDataPlan? customerData)
    {
        Source = source;
        Relationships = relationships;
        _pageIds = pageIds;
        _targetIds = targetIds;
        CustomerData = customerData;
    }

    /// <summary>Gets the name of the presentation part in the saved package.</summary>
    public PartName Source { get; }

    /// <summary>
    /// Gets every relationship of the presentation part: the relationships that were given and are kept, in their order, followed by the new ones in the order of
    /// SR-PPTX-005. The relationships part is written from this list.
    /// </summary>
    public ImmutableArray<Relationship> Relationships { get; }

    /// <summary>Gets the plan of the customer data of the presentation, or <see langword="null"/> when none was planned.</summary>
    public CustomerDataPlan? CustomerData { get; }

    /// <summary>Gets the identifier of the relationship that leads to the part of a page.</summary>
    /// <param name="page">A slide master, slide, notes master or handout master of the presentation.</param>
    /// <param name="id">The identifier, or <see langword="null"/> when the plan has no relationship for the page.</param>
    /// <returns><see langword="true"/> when the plan has a relationship for the page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public bool TryGetId(SlideBase page, out string? id)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _pageIds.TryGetValue(page, out id);
    }

    /// <summary>Gets the identifier of the relationship that leads to one of the other targets that the plan was given.</summary>
    /// <param name="target">The name of the target part.</param>
    /// <param name="id">The identifier, or <see langword="null"/> when the plan was given no such target.</param>
    /// <returns><see langword="true"/> when the plan has a relationship for the target.</returns>
    public bool TryGetId(PartName target, out string? id)
    {
        return _targetIds.TryGetValue(target, out id);
    }
}

/// <summary>
/// Writes the presentation part, <c>p:presentation</c>, from the chapter 07 model (spec 21 sections 5.2 and 6.8, SR-PPTX-020, SR-PPTX-021, SR-PPTX-005,
/// FR-PPTX-075, spec 07 SR-DOM-001 to SR-DOM-011): the inverse of <see cref="PresentationPartReader"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Relationships.</b> <see cref="PlanRelationships"/> gives every page that an ID list names a relationship of the presentation part: a relationship of the
/// right type to the part of the page that the part has already keeps its identifier, a new one is appended with the next free identifier
/// (<see cref="RelationshipIdAllocator"/>), and new relationships are appended in the order of SR-PPTX-005: slide masters, notes master, handout master, slides,
/// then the other targets the save gives (presentation and view properties, themes, table styles, comment and modern authors), then the custom XML items and the
/// tags of the customer data, then embedded fonts, the VBA project and every other kind. A relationship to a slide master, slide, notes master or handout master
/// that no page uses any more, and a second relationship to the part of a page, is dropped: no element refers to it (FR-PPTX-070). Every other relationship that
/// was given is kept as it is, so that preserved content such as <c>p:smartTags</c> keeps its target.
/// </para>
/// <para>
/// <b>Children.</b> The children are written in the order of SR-PPTX-020. <c>p:sldMasterIdLst</c> and <c>p:sldIdLst</c> are always
/// written, empty when the presentation has no such page (SR-PPTX-021); <c>p:notesMasterIdLst</c> and <c>p:handoutMasterIdLst</c> only with such a master, because
/// PowerPoint does not open a file with an empty <c>p:notesMasterIdLst</c>, which SR-PPTX-021 asks for. <c>p:sldSz</c> and
/// <c>p:notesSz</c> are always written; <c>p:sldSz@type</c> is the token of the preset, left out for <see cref="SlideSizePreset.Widescreen"/> and
/// <see cref="SlideSizePreset.Custom"/> (SR-DOM-005), except that a custom size with the sides of Widescreen writes <c>custom</c>, which is the schema default,
/// so that it does not read back as Widescreen. The custom shows, the photo album and the kinsoku settings are written when the presentation has them, the
/// customer data when its plan has content (<see cref="CustomerDataMapper"/>), and the hand-off rows of <c>p:embeddedFontLst</c>, <c>p:defaultTextStyle</c> and
/// <c>p:modifyVerifier</c> through the write delegate of their row when the owner chapter registered one.
/// </para>
/// <para>
/// <b>Attributes.</b> The attributes of <see cref="Presentation.Settings"/> that are declared are written, also when they hold the schema default, so that a
/// round trip keeps what the file said; <c>firstSlideNum</c> is left out when it is 1. <c>conformance="strict"</c> is written for Strict output and nothing for
/// Transitional and the first edition (FR-PPTX-075). The names are the Transitional ones; the Strict namespaces are the concern of the layer that translates
/// the part.
/// </para>
/// <para>
/// <b>Preserved content.</b> Everything goes through one <see cref="PreservedXmlEmitter"/>, which declares on the root what the payloads need. The payloads of
/// <see cref="Presentation.Settings"/> follow the anchors of the reader: attributes after the known ones, and an element at <c>BeforeChild(k)</c> in front of the
/// child of slot k of SR-PPTX-020, k from 0 (<c>p:sldMasterIdLst</c>) to 14 (<c>p:extLst</c>), 15 being the end. A preserved element of the schema, such as
/// <c>p:smartTags</c>, sits at its own slot and is therefore written in its place; one that the model writes itself in this save is not written twice. A
/// custom show, the photo album and the kinsoku settings write theirs the same way with the anchors of their known children. The extension lists go through
/// <see cref="ExtensionListHandler.Write"/> with the layouts the reader returned.
/// </para>
/// <para>A writer writes the part of one save, on one thread; <see cref="Write"/> may be called again for another stream.</para>
/// </remarks>
internal sealed class PresentationPartWriter
{
    private const string P = PptxNames.PresentationMl;
    private const string PrefixP = "p";
    private const string RelationshipId = "r:id";
    private const int SlotSlideMasters = 0;
    private const int SlotNotesMasters = 1;
    private const int SlotHandoutMasters = 2;
    private const int SlotSlides = 3;
    private const int SlotSlideSize = 4;
    private const int SlotNotesSize = 5;
    private const int SlotEmbeddedFonts = 7;
    private const int SlotCustomShows = 8;
    private const int SlotPhotoAlbum = 9;
    private const int SlotCustomerData = 10;
    private const int SlotKinsoku = 11;
    private const int SlotDefaultTextStyle = 12;
    private const int SlotModifyVerifier = 13;
    private const int SlotExtensionList = 14;
    private const int SlotCount = 15;

    // The sides that a p:sldSz without a type reads as Widescreen with (SR-DOM-005).
    private const long WidescreenWidthEmu = 12_192_000;
    private const long WidescreenHeightEmu = 6_858_000;

    // SR-PPTX-005 for new relationships; the ranks of the kinds before the customer data, and the kinds of the ID lists.
    private static readonly PartKind[] s_beforeCustomerData =
    [
        PartKind.SlideMaster,
        PartKind.NotesMaster,
        PartKind.HandoutMaster,
        PartKind.Slide,
        PartKind.PresentationProperties,
        PartKind.ViewProperties,
        PartKind.Theme,
        PartKind.TableStyles,
        PartKind.CommentAuthors,
        PartKind.ModernAuthors,
    ];

    private static readonly PartKind[] s_afterCustomerData =
    [
        PartKind.CustomXmlItem,
        PartKind.Tags,
        PartKind.EmbeddedFont,
        PartKind.VbaProject,
    ];

    private static readonly PptxAttributeOrder s_rootOrder = new(
        "serverZoom",
        "firstSlideNum",
        "showSpecialPlsOnTitleSld",
        "rtl",
        "removePersonalInfoOnSave",
        "compatMode",
        "strictFirstAndLastChars",
        "embedTrueTypeFonts",
        "saveSubsetFonts",
        "autoCompressPictures",
        "bookmarkIdSeed",
        "conformance");

    private static readonly PptxAttributeOrder s_idEntryOrder = new("id", RelationshipId);
    private static readonly PptxAttributeOrder s_relationshipOrder = new(RelationshipId);
    private static readonly PptxAttributeOrder s_sizeOrder = new("cx", "cy", "type");
    private static readonly PptxAttributeOrder s_customShowOrder = new("name", "id");
    private static readonly PptxAttributeOrder s_photoAlbumOrder = new("bw", "showCaptions", "layout", "frame");
    private static readonly PptxAttributeOrder s_kinsokuOrder = new("lang", "invalStChars", "invalEndChars");

    private readonly Presentation _presentation;
    private readonly PresentationPartRelationships _relationships;
    private readonly OoxmlConformance _conformance;
    private readonly IReadOnlyDictionary<ModelNode, ExtensionListLayout>? _extensionLists;
    private readonly EmbeddedFontListPlan? _fonts;
    private readonly McePartContext? _readContext;
    private readonly PptxElementHandlerTable _handlers;
    private readonly PptxExtensionTable _extensionTable;
    private readonly ExtensionListHandler _extensions;
    private readonly SlideSubsetPlan? _subset;

    // The custom shows of the save, set by Write: those of the subset plan, trimmed, or every show of the presentation.
    private IReadOnlyList<PlannedCustomShow> _shows = [];

    /// <summary>Initializes a writer of the presentation part of a save.</summary>
    /// <param name="presentation">The presentation to write.</param>
    /// <param name="relationships">The relationships of the part, from <see cref="PlanRelationships"/> for this presentation.</param>
    /// <param name="conformance">The conformance class of the save: Transitional, Strict or the first edition of ECMA-376; the save resolves <see cref="OoxmlConformance.AsLoaded"/> first.</param>
    /// <param name="extensionLists">The extension list layouts that <see cref="PresentationPartReader.Read"/> returned (<see cref="PresentationPartReadResult.ExtensionLists"/>), or <see langword="null"/> for a presentation that was not read from a package.</param>
    /// <param name="readContext">The markup-compatibility values of the part as it was read, which give the order of the tokens on the root, or <see langword="null"/>.</param>
    /// <param name="handlers">The element hand-off table; <see cref="PptxElementHandlers.Default"/> when <see langword="null"/>.</param>
    /// <param name="extensions">The extension table; <see cref="PptxExtensions.Default"/> when <see langword="null"/>.</param>
    /// <param name="subset">The plan of a save of selected slides (<see cref="SlideSubsetPlanner.Plan"/>, FR-PPTX-009), or <see langword="null"/> to write every slide; it must be the plan that <see cref="PlanRelationships"/> was given.</param>
    /// <param name="fonts">The plan of the parts of new embedded fonts, or <see langword="null"/> when there are none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="relationships"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    /// <exception cref="ArgumentException"><paramref name="subset"/> is a plan for another presentation.</exception>
    public PresentationPartWriter(
        Presentation presentation,
        PresentationPartRelationships relationships,
        OoxmlConformance conformance,
        IReadOnlyDictionary<ModelNode, ExtensionListLayout>? extensionLists = null,
        McePartContext? readContext = null,
        PptxElementHandlerTable? handlers = null,
        PptxExtensionTable? extensions = null,
        SlideSubsetPlan? subset = null,
        EmbeddedFontListPlan? fonts = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(relationships);
        if (subset is not null && !ReferenceEquals(subset.Presentation, presentation))
        {
            throw new ArgumentException("The slide subset plan is for another presentation.", nameof(subset));
        }

        if (conformance is not (OoxmlConformance.Transitional or OoxmlConformance.Strict or OoxmlConformance.Ecma376First))
        {
            throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "The conformance class of a write is Transitional, Strict or Ecma376First.");
        }

        _presentation = presentation;
        _relationships = relationships;
        _conformance = conformance;
        _extensionLists = extensionLists;
        _fonts = fonts;
        _readContext = readContext;
        _handlers = handlers ?? PptxElementHandlers.Default;
        _extensionTable = extensions ?? PptxExtensions.Default;
        _extensions = extensions is null ? ExtensionListHandler.Default : new ExtensionListHandler(extensions);
        _subset = subset;
    }

    // ---- relationships --------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Plans the relationships of the presentation part for a save (spec 21 section 6.5, SR-PPTX-005, FR-PPTX-070); see the remarks of the class.
    /// </summary>
    /// <param name="presentation">The presentation to save.</param>
    /// <param name="source">The name of the presentation part in the saved package.</param>
    /// <param name="existing">The relationships of the presentation part so far, with their internal targets resolved to the names of the saved package: those of the source for a loaded presentation, empty for a new one.</param>
    /// <param name="pagePart">Gives the name, in the saved package, of the part of each slide master, slide, notes master and handout master of the presentation.</param>
    /// <param name="otherTargets">The other parts the presentation part relates to in this save, such as the presentation properties or the theme; <see langword="null"/> for none.</param>
    /// <param name="customerData">
    /// Plans the customer data of the presentation over the relationships planned so far, normally a call of <see cref="CustomerDataMapper.Plan"/> with
    /// <see cref="Presentation.ExistingCustomData"/>; it is called at the place of the custom XML items in the order of SR-PPTX-005. <see langword="null"/> when the save
    /// plans no customer data.
    /// </param>
    /// <param name="subset">The plan of a save of selected slides (<see cref="SlideSubsetPlanner.Plan"/>, FR-PPTX-009), or <see langword="null"/> to relate to every slide. A slide that the plan leaves out gets no relationship, and the one that the part had to it is dropped.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="pagePart"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="existing"/> is not initialized or holds <see langword="null"/>, <paramref name="source"/> is <c>default</c>, or <paramref name="subset"/> is a plan for another presentation.</exception>
    public static PresentationPartRelationships PlanRelationships(
        Presentation presentation,
        PartName source,
        ImmutableArray<Relationship> existing,
        Func<SlideBase, PartName> pagePart,
        IReadOnlyList<PresentationPartTarget>? otherTargets = null,
        Func<ImmutableArray<Relationship>, CustomerDataPlan>? customerData = null,
        SlideSubsetPlan? subset = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(pagePart);
        if (subset is not null && !ReferenceEquals(subset.Presentation, presentation))
        {
            throw new ArgumentException("The slide subset plan is for another presentation.", nameof(subset));
        }

        if (existing.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(existing));
        }

        if (source == default)
        {
            throw new ArgumentException("The part name is not initialized.", nameof(source));
        }

        // The links that the part needs, in the order of SR-PPTX-005 inside each kind: the pages in list order, then the other targets as given.
        var links = new List<Link>();
        foreach (SlideMaster master in presentation.Masters)
        {
            links.Add(new Link(PartKind.SlideMaster, pagePart(master), master));
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            links.Add(new Link(PartKind.NotesMaster, pagePart(notesMaster), notesMaster));
        }

        if (presentation.HandoutMaster is { } handoutMaster)
        {
            links.Add(new Link(PartKind.HandoutMaster, pagePart(handoutMaster), handoutMaster));
        }

        IEnumerable<Slide> slides = subset is null ? presentation.Slides : subset.Slides;
        foreach (Slide slide in slides)
        {
            links.Add(new Link(PartKind.Slide, pagePart(slide), slide));
        }

        if (otherTargets is not null)
        {
            foreach (PresentationPartTarget target in otherTargets)
            {
                links.Add(new Link(target.Kind, target.Target, null));
            }
        }

        // Each link takes the first relationship of its kind to its target; a page relationship that no link takes is dropped.
        bool[] taken = new bool[existing.Length];
        string?[] linkIds = new string?[links.Count];
        for (int i = 0; i < links.Count; i++)
        {
            Link link = links[i];
            for (int j = 0; j < existing.Length; j++)
            {
                Relationship relationship = existing[j] ?? throw new ArgumentException("A relationship is null.", nameof(existing));
                if (relationship.TargetMode == TargetMode.Internal
                    && relationship.ResolvedTarget == link.Target
                    && KindOf(relationship) == link.Kind)
                {
                    taken[j] = true;
                    linkIds[i] = relationship.Id;
                    break;
                }
            }
        }

        ImmutableArray<Relationship>.Builder kept = ImmutableArray.CreateBuilder<Relationship>(existing.Length + links.Count);
        for (int j = 0; j < existing.Length; j++)
        {
            Relationship relationship = existing[j] ?? throw new ArgumentException("A relationship is null.", nameof(existing));
            if (taken[j] || !IsPageKind(KindOf(relationship)) || relationship.TargetMode != TargetMode.Internal)
            {
                kept.Add(relationship);
            }
        }

        // New relationships: the kinds before the customer data, the customer data, then the rest (SR-PPTX-005).
        ImmutableArray<Relationship> current = kept.ToImmutable();
        current = AllocateNew(current, source, links, linkIds, static kind => Rank(kind) < s_beforeCustomerData.Length);
        CustomerDataPlan? customerPlan = null;
        if (customerData is not null)
        {
            customerPlan = customerData(current);
            current = customerPlan.Relationships;
        }

        current = AllocateNew(current, source, links, linkIds, static kind => Rank(kind) >= s_beforeCustomerData.Length);

        var pageIds = new Dictionary<SlideBase, string>(ReferenceEqualityComparer.Instance);
        var targetIds = new Dictionary<PartName, string>();
        for (int i = 0; i < links.Count; i++)
        {
            if (links[i].Page is { } page)
            {
                pageIds[page] = linkIds[i]!;
            }
            else
            {
                _ = targetIds.TryAdd(links[i].Target, linkIds[i]!);
            }
        }

        return new PresentationPartRelationships(source, current, pageIds, targetIds, customerPlan);
    }

    // Gives the links of the selected kinds that have no relationship yet a new one, in the order of SR-PPTX-005 and then of the links; a link to a target that
    // an earlier link of the same kind took shares its relationship.
    private static ImmutableArray<Relationship> AllocateNew(
        ImmutableArray<Relationship> relationships,
        PartName source,
        List<Link> links,
        string?[] linkIds,
        Func<PartKind, bool> select)
    {
        var pending = new List<int>();
        for (int i = 0; i < links.Count; i++)
        {
            if (linkIds[i] is null && select(links[i].Kind))
            {
                pending.Add(i);
            }
        }

        if (pending.Count == 0)
        {
            return relationships;
        }

        pending.Sort((left, right) =>
        {
            int byRank = Rank(links[left].Kind).CompareTo(Rank(links[right].Kind));
            return byRank != 0 ? byRank : left.CompareTo(right);
        });

        var ids = new RelationshipIdAllocator();
        foreach (Relationship relationship in relationships)
        {
            _ = ids.Reserve(relationship.Id);
        }

        var created = new Dictionary<(PartKind Kind, PartName Target), string>();
        var result = relationships.ToBuilder();
        foreach (int index in pending)
        {
            Link link = links[index];
            if (created.TryGetValue((link.Kind, link.Target), out string? shared))
            {
                linkIds[index] = shared;
                continue;
            }

            string id = ids.Allocate();
            string type = PptxPartTable.Get(link.Kind).RelationshipTypes[0];
            result.Add(new Relationship(id, type, source.MakeRelative(link.Target), TargetMode.Internal) { ResolvedTarget = link.Target });
            created.Add((link.Kind, link.Target), id);
            linkIds[index] = id;
        }

        return result.ToImmutable();
    }

    private static PartKind KindOf(Relationship relationship)
    {
        return PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) ? row.Kind : PartKind.Unknown;
    }

    private static bool IsPageKind(PartKind kind)
    {
        return kind is PartKind.SlideMaster or PartKind.Slide or PartKind.NotesMaster or PartKind.HandoutMaster;
    }

    // The place of a kind in SR-PPTX-005; kinds that the list does not name come last.
    private static int Rank(PartKind kind)
    {
        int index = Array.IndexOf(s_beforeCustomerData, kind);
        if (index >= 0)
        {
            return index;
        }

        index = Array.IndexOf(s_afterCustomerData, kind);
        return index >= 0 ? s_beforeCustomerData.Length + index : s_beforeCustomerData.Length + s_afterCustomerData.Length;
    }

    // ---- part ------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes the part.</summary>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation, which receives the diagnostics of the writer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written, or the text of a preserved payload is not well-formed XML.</exception>
    /// <exception cref="InvalidOperationException">A page or a slide of a custom show has no relationship in the plan; the plan was made for another state of the presentation.</exception>
    public void Write(Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        string partName = _relationships.Source.Value;
        PresentationSettings settings = _presentation.Settings;
        var emitter = new PreservedXmlEmitter(scope, _readContext, partName);
        _ = emitter.Plan(settings);
        _shows = WrittenCustomShows();
        foreach (PlannedCustomShow planned in _shows)
        {
            _ = emitter.Plan(planned.Show);
        }

        foreach (SlideBase page in ListedPages())
        {
            if (page.ListEntryContent is { } content)
            {
                _ = emitter.Plan(content);
            }
        }

        PhotoAlbumSettings? album = _presentation.PhotoAlbum;
        if (album is not null)
        {
            _ = emitter.Plan(album);
        }

        KinsokuSettings? kinsoku = _presentation.Kinsoku;
        if (kinsoku is not null)
        {
            _ = emitter.Plan(kinsoku);
        }

        foreach (ModelNode node in DefaultTextStyleMapper.NodesOf(_presentation))
        {
            _ = emitter.Plan(node);
        }

        var namespaces = new NamespaceOrder(PrefixP, P);
        UseNamespaces(namespaces);

        using var writer = new PptxXmlWriter(output, scope, partName, _conformance);
        emitter.StartRoot(writer, PptxNames.Presentation, namespaces, s_rootOrder);
        WriteRootAttributes(writer, settings);
        _ = emitter.WriteAttributes(writer.Writer, settings);

        for (int slot = 0; slot < SlotCount; slot++)
        {
            WriteGap(writer, emitter, settings, slot, ModelWrites(slot) ? ElementOf(slot) : null);
            WriteSlot(writer, emitter, slot);
        }

        WriteTrailingGaps(writer, emitter, settings, SlotCount);
        writer.EndElement();
        writer.Complete();
    }

    // The namespaces that the content of the model uses, before the root is started (FR-PPTX-061): r for the relationship identifiers, a for the default text
    // style of a registered writer, and the namespaces of the extensions that owners will write.
    private void UseNamespaces(NamespaceOrder namespaces)
    {
        bool relationships = _presentation.Masters.Count > 0 || _presentation.NotesMaster is not null || _presentation.HandoutMaster is not null
            || WrittenSlideCount() > 0 || _relationships.CustomerData is { HasContent: true } || HasRowWriter(PptxNames.EmbeddedFontLst) || !_presentation.FontsForReading.IsAsRead;
        foreach (PlannedCustomShow planned in _shows)
        {
            relationships |= planned.Slides.Length > 0;
        }

        // The colors of guides are DrawingML too.
        if (HasRowWriter(PptxNames.DefaultTextStyle) || DefaultTextStyleMapper.IsWritten(_presentation) || Mapping.GuideListMapper.HasGuides(_presentation) || Mapping.GuideListMapper.HasNotesGuides(_presentation))
        {
            _ = namespaces.UseKnown("a");
        }

        if (relationships)
        {
            _ = namespaces.UseKnown("r");
        }

        UseExtensionNamespaces(namespaces, PptxNames.Presentation, ExtensionOwner);
        foreach (PlannedCustomShow planned in _shows)
        {
            UseExtensionNamespaces(namespaces, "custShow", planned.Show);
        }

        if (_presentation.PhotoAlbum is { } album)
        {
            UseExtensionNamespaces(namespaces, "photoAlbum", album);
        }
    }

    // The prefix of the element of each extension that its owner writes under the parent, bound to the namespace of the row.
    private void UseExtensionNamespaces(NamespaceOrder namespaces, string parentLocalName, object owner)
    {
        foreach (PptxExtensionRow row in _extensionTable.GetRows(P, parentLocalName))
        {
            if (row.Write is null || row.ElementNamespace is not { Length: > 0 } namespaceUri || (row.IsPresent is { } present && !present(owner)))
            {
                continue;
            }

            int colon = row.Element.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                _ = namespaces.Use(row.Element[..colon], namespaceUri);
            }
        }
    }

    private bool HasRowWriter(string childLocalName)
    {
        return _handlers.TryGet(PartKind.Presentation, null, P, childLocalName, out PptxElementHandlerRow? row) && row.Write is not null;
    }

    // SR-DOM-001 and FR-PPTX-075: the declared settings in schema order, firstSlideNum when it is not 1, conformance for Strict.
    private void WriteRootAttributes(PptxXmlWriter writer, PresentationSettings settings)
    {
        if (settings.ServerZoom is { } zoom)
        {
            writer.WritePercentage("serverZoom", zoom, PercentageType.Percentage);
        }

        writer.WriteInt32("firstSlideNum", _presentation.FirstSlideNumber, omitWhen: 1);
        WriteFlag(writer, "showSpecialPlsOnTitleSld", settings.ShowSpecialPlaceholdersOnTitleSlide);
        WriteFlag(writer, "rtl", settings.RightToLeft);
        WriteFlag(writer, "removePersonalInfoOnSave", settings.RemovePersonalInfoOnSave);
        WriteFlag(writer, "compatMode", settings.CompatibilityMode);
        WriteFlag(writer, "strictFirstAndLastChars", settings.StrictFirstAndLastChars);
        WriteFlag(writer, "embedTrueTypeFonts", settings.EmbedTrueTypeFonts);
        WriteFlag(writer, "saveSubsetFonts", settings.SaveSubsetFonts);
        WriteFlag(writer, "autoCompressPictures", settings.AutoCompressPictures);
        if (settings.BookmarkIdSeed is { } seed)
        {
            writer.WriteInt64("bookmarkIdSeed", seed);
        }

        if (_conformance == OoxmlConformance.Strict)
        {
            writer.WriteAttribute("conformance", "strict");
        }
    }

    private static void WriteFlag(PptxXmlWriter writer, string name, bool? value)
    {
        if (value is { } flag)
        {
            writer.WriteBoolean(name, flag);
        }
    }

    // ---- children ---------------------------------------------------------------------------------------------------------------------------------------------------

    // Whether the model writes the element of a slot in this save, so that a preserved element of the same name at that slot is not written a second time.
    private bool ModelWrites(int slot)
    {
        return slot switch
        {
            SlotCustomerData => _relationships.CustomerData is { HasContent: true },
            SlotEmbeddedFonts => !_presentation.FontsForReading.IsAsRead || HasRowWriter(ElementOf(slot)),
            SlotDefaultTextStyle or SlotModifyVerifier => HasRowWriter(ElementOf(slot)),
            _ => false,
        };
    }

    private static string ElementOf(int slot)
    {
        return slot switch
        {
            SlotCustomerData => PptxNames.CustDataLst,
            SlotEmbeddedFonts => PptxNames.EmbeddedFontLst,
            SlotDefaultTextStyle => PptxNames.DefaultTextStyle,
            SlotModifyVerifier => PptxNames.ModifyVerifier,
            _ => string.Empty,
        };
    }

    private void WriteSlot(PptxXmlWriter writer, PreservedXmlEmitter emitter, int slot)
    {
        switch (slot)
        {
            case SlotSlideMasters:
                WriteIdList(writer, emitter, "sldMasterIdLst", "sldMasterId", _presentation.Masters, withId: true);
                break;
            case SlotNotesMasters:
                if (_presentation.NotesMaster is { } notes)
                {
                    WriteIdList(writer, emitter, "notesMasterIdLst", "notesMasterId", OneOrNone(notes), withId: false);
                }
                break;
            case SlotHandoutMasters:
                if (_presentation.HandoutMaster is { } handout)
                {
                    WriteIdList(writer, emitter, "handoutMasterIdLst", "handoutMasterId", OneOrNone(handout), withId: false);
                }

                break;
            case SlotSlides:
                WriteIdList(writer, emitter, "sldIdLst", "sldId", WrittenSlides(), withId: true);
                break;
            case SlotSlideSize:
                WriteSlideSize(writer, _presentation.SlideSize);
                break;
            case SlotNotesSize:
                writer.StartElement(PrefixP, "notesSz", s_sizeOrder);
                writer.WriteCoordinate("cx", _presentation.NotesSize.Width, CoordinateType.PositiveCoordinate);
                writer.WriteCoordinate("cy", _presentation.NotesSize.Height, CoordinateType.PositiveCoordinate);
                writer.EndElement();
                break;
            case SlotCustomShows:
                WriteCustomShows(writer, emitter);
                break;
            case SlotPhotoAlbum:
                if (_presentation.PhotoAlbum is { } album)
                {
                    WritePhotoAlbum(writer, emitter, album);
                }

                break;
            case SlotCustomerData:
                if (_relationships.CustomerData is { HasContent: true } plan)
                {
                    CustomerDataMapper.Write(writer, plan);
                }

                break;
            case SlotKinsoku:
                if (_presentation.Kinsoku is { } kinsoku)
                {
                    WriteKinsoku(writer, emitter, kinsoku);
                }

                break;
            case SlotEmbeddedFonts or SlotDefaultTextStyle or SlotModifyVerifier:
                if (_handlers.TryGet(PartKind.Presentation, null, P, ElementOf(slot), out PptxElementHandlerRow? row) && row.Write is { } write)
                {
                    write(writer.Writer, _presentation);
                }
                else if (slot == SlotDefaultTextStyle)
                {
                    DefaultTextStyleMapper.Write(writer, _presentation, emitter);
                }
                else if (slot == SlotEmbeddedFonts)
                {
                    EmbeddedFontListMapper.Write(writer, _presentation.FontsForReading, _relationships, _fonts);
                }

                break;
            case SlotExtensionList:
                _ = _extensions.Write(writer, PrefixP, P, PptxNames.Presentation, ExtensionOwner, _presentation.Settings.Preserved, LayoutOf(_presentation.Settings), emitter.WritePreserved);
                break;
            default:
                // Slot 6, p:smartTags, has no model; it is preserved content of its gap.
                break;
        }
    }

    // SR-DOM-002 to SR-DOM-004, SR-PPTX-021.
    private void WriteIdList(PptxXmlWriter writer, PreservedXmlEmitter emitter, string listName, string entryName, IEnumerable<SlideBase> pages, bool withId)
    {
        writer.StartElement(PrefixP, listName);
        foreach (SlideBase page in pages)
        {
            writer.StartElement(PrefixP, entryName, withId ? s_idEntryOrder : s_relationshipOrder);
            if (withId)
            {
                writer.WriteInt64("id", page.PageId);
            }

            writer.WriteAttribute(RelationshipId, IdOf(page));
            if (page.ListEntryContent is { HasPreserved: true } content)
            {
                WriteGap(writer, emitter, content, 0, null);
                _ = _extensions.Write(writer, PrefixP, P, entryName, page, content.Preserved, LayoutOf(content), emitter.WritePreserved);
            }

            writer.EndElement();
        }

        writer.EndElement();
    }

    private IEnumerable<SlideBase> WrittenSlides()
    {
        return _subset is null ? _presentation.Slides : _subset.Slides;
    }

    // The pages that the lists of the part name.
    private IEnumerable<SlideBase> ListedPages()
    {
        return [.. _presentation.Masters, .. OneOrNone(_presentation.NotesMaster), .. OneOrNone(_presentation.HandoutMaster), .. WrittenSlides()];
    }

    private static SlideBase[] OneOrNone(SlideBase? page)
    {
        return page is null ? [] : [page];
    }

    private string IdOf(SlideBase page)
    {
        return _relationships.TryGetId(page, out string? id)
            ? id!
            : throw new InvalidOperationException("The relationship plan of the presentation part has no relationship for " + page.DiagnosticName + ".");
    }

    // SR-DOM-005: Widescreen and Custom write no type, except a custom size with the sides of Widescreen, which writes the schema default custom.
    private static void WriteSlideSize(PptxXmlWriter writer, SlideSize size)
    {
        writer.StartElement(PrefixP, "sldSz", s_sizeOrder);
        writer.WriteCoordinate("cx", size.Width, CoordinateType.PositiveCoordinate32);
        writer.WriteCoordinate("cy", size.Height, CoordinateType.PositiveCoordinate32);
        string? type = size.Preset switch
        {
            SlideSizePreset.Widescreen => null,
            SlideSizePreset.Custom => size.Width.Emu == WidescreenWidthEmu && size.Height.Emu == WidescreenHeightEmu ? "custom" : null,
            _ => ToSlideSizeType(size.Preset),
        };

        if (type is not null)
        {
            writer.WriteAttribute("type", type);
        }

        writer.EndElement();
    }

    // The ST_SlideSizeType tokens of spec 07 section 6.4, the inverse of PresentationPartReader.TryParseSlideSizeType.
    internal static string ToSlideSizeType(SlideSizePreset preset)
    {
        return preset switch
        {
            SlideSizePreset.Screen4x3 => "screen4x3",
            SlideSizePreset.Letter => "letter",
            SlideSizePreset.A4 => "A4",
            SlideSizePreset.Slide35mm => "35mm",
            SlideSizePreset.Overhead => "overhead",
            SlideSizePreset.Banner => "banner",
            SlideSizePreset.Custom => "custom",
            SlideSizePreset.Ledger => "ledger",
            SlideSizePreset.A3 => "A3",
            SlideSizePreset.B4Iso => "B4ISO",
            SlideSizePreset.B5Iso => "B5ISO",
            SlideSizePreset.B4Jis => "B4JIS",
            SlideSizePreset.B5Jis => "B5JIS",
            SlideSizePreset.HagakiCard => "hagakiCard",
            SlideSizePreset.Screen16x9 => "screen16x9",
            SlideSizePreset.Screen16x10 => "screen16x10",
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "The preset has no ST_SlideSizeType token."),
        };
    }

    // SR-DOM-007. The known children of p:custShow are p:sldLst (0) and p:extLst (1), which the anchors of the reader count.
    private void WriteCustomShows(PptxXmlWriter writer, PreservedXmlEmitter emitter)
    {
        if (_shows.Count == 0)
        {
            return;
        }

        writer.StartElement(PrefixP, "custShowLst");
        foreach (PlannedCustomShow planned in _shows)
        {
            CustomShow show = planned.Show;
            writer.StartElement(PrefixP, "custShow", s_customShowOrder);
            writer.WriteAttribute("name", TagsMapper.EscapeUnrepresentable(show.Name));
            writer.WriteInt64("id", show.Id);
            _ = emitter.WriteAttributes(writer.Writer, show);
            WriteGap(writer, emitter, show, 0, null);
            writer.StartElement(PrefixP, "sldLst");
            foreach (Slide slide in planned.Slides)
            {
                writer.StartElement(PrefixP, "sld", s_relationshipOrder);
                writer.WriteAttribute(RelationshipId, IdOf(slide));
                writer.EndElement();
            }

            writer.EndElement();
            WriteGap(writer, emitter, show, 1, null);
            _ = _extensions.Write(writer, PrefixP, P, "custShow", show, show.Preserved, LayoutOf(show), emitter.WritePreserved);
            WriteTrailingGaps(writer, emitter, show, 2);
            writer.EndElement();
        }

        writer.EndElement();
    }

    // The custom shows of the save with the slides of each: those of the subset plan (FR-PPTX-009), or every show of the presentation as it is.
    private ImmutableArray<PlannedCustomShow> WrittenCustomShows()
    {
        if (_subset is not null)
        {
            return _subset.CustomShows;
        }

        ImmutableArray<PlannedCustomShow>.Builder shows = ImmutableArray.CreateBuilder<PlannedCustomShow>(_presentation.CustomShows.Count);
        foreach (CustomShow show in _presentation.CustomShows)
        {
            shows.Add(new PlannedCustomShow(show, [.. show.Slides]));
        }

        return shows.MoveToImmutable();
    }

    // The owner of the extension list of p:presentation that the write and presence delegates of the extension table receive: the presentation, or the plan of a save of
    // selected slides, whose sections are trimmed to the written slides (FR-PPTX-009, SR-DOM-012). A delegate that needs the presentation takes it from the plan.
    private object ExtensionOwner => _subset is null ? _presentation : _subset;

    private int WrittenSlideCount()
    {
        return _subset is null ? _presentation.Slides.Count : _subset.Slides.Length;
    }

    // SR-DOM-008: the declared attributes; the one known child is p:extLst.
    private void WritePhotoAlbum(PptxXmlWriter writer, PreservedXmlEmitter emitter, PhotoAlbumSettings album)
    {
        writer.StartElement(PrefixP, "photoAlbum", s_photoAlbumOrder);
        WriteFlag(writer, "bw", album.BlackAndWhite);
        WriteFlag(writer, "showCaptions", album.ShowCaptions);
        if (album.Layout is { } layout)
        {
            writer.WriteAttribute("layout", PrintAlbumTokens.ToToken(layout));
        }

        if (album.FrameShape is { } frame)
        {
            writer.WriteAttribute("frame", PrintAlbumTokens.ToToken(frame));
        }

        _ = emitter.WriteAttributes(writer.Writer, album);
        WriteGap(writer, emitter, album, 0, null);
        _ = _extensions.Write(writer, PrefixP, P, "photoAlbum", album, album.Preserved, LayoutOf(album), emitter.WritePreserved);
        WriteTrailingGaps(writer, emitter, album, 1);
        writer.EndElement();
    }

    // SR-DOM-009: the character lists are required by the schema and always written.
    private static void WriteKinsoku(PptxXmlWriter writer, PreservedXmlEmitter emitter, KinsokuSettings kinsoku)
    {
        writer.StartElement(PrefixP, "kinsoku", s_kinsokuOrder);
        if (kinsoku.Language is { } language)
        {
            writer.WriteAttribute("lang", TagsMapper.EscapeUnrepresentable(language));
        }

        writer.WriteAttribute("invalStChars", TagsMapper.EscapeUnrepresentable(kinsoku.InvalidLineStartChars));
        writer.WriteAttribute("invalEndChars", TagsMapper.EscapeUnrepresentable(kinsoku.InvalidLineEndChars));
        _ = emitter.WriteAttributes(writer.Writer, kinsoku);
        WriteTrailingGaps(writer, emitter, kinsoku, 0);
        writer.EndElement();
    }

    private ExtensionListLayout? LayoutOf(ModelNode node)
    {
        return _extensionLists is not null && _extensionLists.TryGetValue(node, out ExtensionListLayout? layout) ? layout : null;
    }

    // ---- preserved content ------------------------------------------------------------------------------------------------------------------------------------------

    // The element payloads of a gap of a node, in their order; a PresentationML element named skipName is left out, because the model writes it in this save.
    private static void WriteGap(PptxXmlWriter writer, PreservedXmlEmitter emitter, ModelNode node, int gap, string? skipName)
    {
        if (node.PreservedOrNull is not { Count: > 0 } preserved)
        {
            return;
        }

        foreach (PreservedPayload payload in preserved.GetInGap(gap))
        {
            if (payload.Kind == PreservedKind.Attribute)
            {
                continue;
            }

            if (skipName is not null
                && string.Equals(payload.NamespaceUri, P, StringComparison.Ordinal)
                && string.Equals(payload.LocalName, skipName, StringComparison.Ordinal))
            {
                continue;
            }

            _ = emitter.WritePayload(writer.Writer, payload);
        }
    }

    // The gaps from first to the last one that holds a payload, so that content behind the last known child is not lost.
    private static void WriteTrailingGaps(PptxXmlWriter writer, PreservedXmlEmitter emitter, ModelNode node, int first)
    {
        if (node.PreservedOrNull is not { Count: > 0 } preserved)
        {
            return;
        }

        int last = first - 1;
        foreach (PreservedPayload payload in preserved)
        {
            if (payload.Anchor.IsChildRelative)
            {
                int gap = payload.Anchor.Kind == PreservedAnchorKind.AfterChild ? payload.Anchor.ChildIndex + 1 : payload.Anchor.ChildIndex;
                last = Math.Max(last, gap);
            }
        }

        for (int gap = first; gap <= last; gap++)
        {
            WriteGap(writer, emitter, node, gap, null);
        }
    }

    // One link of the presentation part: the kind and target of a relationship it needs, and the page it is for.
    private readonly record struct Link(PartKind Kind, PartName Target, SlideBase? Page);
}
