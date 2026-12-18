// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Runtime.CompilerServices;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>The comment parts that one slide has in a save: its legacy comments part and its modern comments part, each <see langword="null"/> when the slide has no comment of that storage.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="LegacyPart">The name of the legacy comments part (<c>/ppt/comments/comment{n}.xml</c>) in the saved package, or <see langword="null"/>.</param>
/// <param name="ModernPart">The name of the modern comments part (<c>/ppt/comments/modernComment_{sldId}_{n:X8}.xml</c>) in the saved package, or <see langword="null"/>.</param>
internal readonly record struct SlideCommentParts(Slide Slide, PartName? LegacyPart, PartName? ModernPart);

/// <summary>
/// The comment parts of one save and how they are related (spec 07 sections 5.4, 5.5 and 6.8, SR-DOM-055, FR-DOM-170; spec 21 sections 6.4 and 6.5), as
/// <see cref="CommentPartsWiring.Plan"/> works them out. The plan is for one save of one presentation; it holds no part content.
/// </summary>
/// <remarks>
/// <para>
/// A package writer asks the plan for the part targets of the presentation part (<see cref="PresentationTargets"/>, which go to
/// <see cref="PresentationPartWriter.PlanRelationships"/>), for the relationships of each slide part (<see cref="PlanSlideRelationships"/>), for the candidates of the
/// part plan (<see cref="CreateEntries"/>) and, while the archive is written, for the content of a comment part (<see cref="TryWritePart"/>).
/// </para>
/// </remarks>
internal sealed class CommentPartsPlan
{
    private static readonly string s_legacyType = PptxPartTable.Get(PartKind.LegacyComments).RelationshipTypes[0];
    private static readonly string s_modernType = PptxPartTable.Get(PartKind.ModernComments).RelationshipTypes[0];

    private readonly Presentation _presentation;
    private readonly Dictionary<PartName, (PartKind Kind, Slide? Slide)> _parts = [];
    private readonly Dictionary<Slide, SlideCommentParts> _slides = new(ReferenceEqualityComparer.Instance);

    internal CommentPartsPlan(
        Presentation presentation,
        ImmutableArray<SlideCommentParts> slides,
        PartName? authorsPart,
        PartName? modernAuthorsPart,
        int convertedComments)
    {
        _presentation = presentation;
        Slides = slides;
        AuthorsPart = authorsPart;
        ModernAuthorsPart = modernAuthorsPart;
        ConvertedComments = convertedComments;

        foreach (SlideCommentParts parts in slides)
        {
            _slides.Add(parts.Slide, parts);
            if (parts.LegacyPart is { } legacy)
            {
                _parts.Add(legacy, (PartKind.LegacyComments, parts.Slide));
            }

            if (parts.ModernPart is { } modern)
            {
                _parts.Add(modern, (PartKind.ModernComments, parts.Slide));
            }
        }

        ImmutableArray<PresentationPartTarget>.Builder targets = ImmutableArray.CreateBuilder<PresentationPartTarget>(2);
        if (authorsPart is { } authors)
        {
            _parts.Add(authors, (PartKind.CommentAuthors, null));
            targets.Add(new PresentationPartTarget(PartKind.CommentAuthors, authors));
        }

        if (modernAuthorsPart is { } modernAuthors)
        {
            _parts.Add(modernAuthors, (PartKind.ModernAuthors, null));
            targets.Add(new PresentationPartTarget(PartKind.ModernAuthors, modernAuthors));
        }

        PresentationTargets = targets.ToImmutable();
    }

    /// <summary>Gets the comment parts of the slides that the save writes, in slide order; a slide without comments is listed with no part.</summary>
    public ImmutableArray<SlideCommentParts> Slides { get; }

    /// <summary>Gets the name of the legacy comment authors part (<c>/ppt/commentAuthors.xml</c>), or <see langword="null"/> when the save writes none.</summary>
    public PartName? AuthorsPart { get; }

    /// <summary>Gets the name of the modern authors part (<c>/ppt/authors.xml</c>), or <see langword="null"/> when the save writes none.</summary>
    public PartName? ModernAuthorsPart { get; }

    /// <summary>Gets the number of comments and replies that the storage conversion switched (<see cref="CommentStorageConverter.Convert"/>).</summary>
    public int ConvertedComments { get; }

    /// <summary>
    /// Gets the authors parts as targets of the presentation part, in the order of SR-PPTX-005 (comment authors, then modern authors), for the
    /// <c>otherTargets</c> of <see cref="PresentationPartWriter.PlanRelationships"/>.
    /// </summary>
    public ImmutableArray<PresentationPartTarget> PresentationTargets { get; }

    /// <summary>Gets the parts of the plan: the comment parts of the slides and the authors parts, in the order of <see cref="Slides"/> then the authors parts.</summary>
    public IEnumerable<PartName> Parts
    {
        get
        {
            foreach (SlideCommentParts parts in Slides)
            {
                if (parts.LegacyPart is { } legacy)
                {
                    yield return legacy;
                }

                if (parts.ModernPart is { } modern)
                {
                    yield return modern;
                }
            }

            if (AuthorsPart is { } authors)
            {
                yield return authors;
            }

            if (ModernAuthorsPart is { } modernAuthors)
            {
                yield return modernAuthors;
            }
        }
    }

    /// <summary>
    /// Drops the relationships of the presentation part to an authors part that this save does not write, for the <c>existing</c> relationships of
    /// <see cref="PresentationPartWriter.PlanRelationships"/>: that method keeps every relationship it is given that is not one to a page, so a stale one would be left to
    /// the part plan to drop. The relationships to the authors parts that the save writes, and every other relationship, are kept as they are.
    /// </summary>
    /// <param name="existing">The relationships of the presentation part so far, with their internal targets resolved to the names of the saved package.</param>
    /// <returns>The relationships without the stale ones; <paramref name="existing"/> itself when none is stale.</returns>
    /// <exception cref="ArgumentException"><paramref name="existing"/> is not initialized.</exception>
    public ImmutableArray<Relationship> PrunePresentationRelationships(ImmutableArray<Relationship> existing)
    {
        if (existing.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(existing));
        }

        ImmutableArray<Relationship>.Builder? kept = null;
        for (int i = 0; i < existing.Length; i++)
        {
            Relationship relationship = existing[i];
            PartKind kind = CommentPartsWiring.KindOf(relationship);
            bool stale = relationship.TargetMode == TargetMode.Internal
                && ((kind == PartKind.CommentAuthors && relationship.ResolvedTarget != AuthorsPart)
                    || (kind == PartKind.ModernAuthors && relationship.ResolvedTarget != ModernAuthorsPart));
            if (stale)
            {
                kept ??= existing.ToBuilder();
                _ = kept.Remove(relationship);
            }
        }

        return kept is null ? existing : kept.ToImmutable();
    }

    /// <summary>
    /// Relates a slide part to its comment parts (SR-DOM-042, SR-DOM-051, SR-DOM-055): a relationship that already leads to the planned part keeps its identifier, a new one is
    /// appended with the next free identifier, and a relationship of a comment type to any other target is dropped, as the slide no longer has comments of that storage. The
    /// identifier of the relationship to the modern comments part is what <c>p188:commentRel</c> carries; it is kept for the write of the slide part, which writes the
    /// extension while it is kept (<see cref="CommentPartsWiring.HasCommentRelationship"/>), and forgotten when the slide has no modern comments part.
    /// </summary>
    /// <param name="slide">The slide, which the plan was made for.</param>
    /// <param name="slidePart">The name of the slide part in the saved package.</param>
    /// <param name="relationships">The relationships of the slide part as planned so far.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized, or <paramref name="slide"/> is not a slide of the plan.</exception>
    public ImmutableArray<Relationship> PlanSlideRelationships(Slide slide, PartName slidePart, ImmutableArray<Relationship> relationships)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (relationships.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(relationships));
        }

        if (!_slides.TryGetValue(slide, out SlideCommentParts parts))
        {
            throw new ArgumentException("The slide is not a slide of the comment parts plan.", nameof(slide));
        }

        ImmutableArray<Relationship> planned = Prune(relationships, parts);
        if (parts.LegacyPart is { } legacy)
        {
            planned = CustomerDataMapper.EnsureRelationship(planned, s_legacyType, slidePart, legacy, out _);
        }

        if (parts.ModernPart is { } modern)
        {
            planned = CustomerDataMapper.EnsureRelationship(planned, s_modernType, slidePart, modern, out string id);
            CommentPartsWiring.SetCommentRelationship(slide, id);
        }
        else
        {
            CommentPartsWiring.SetCommentRelationship(slide, null);
        }

        return planned;
    }

    /// <summary>
    /// Makes the candidates of the part plan for the comment parts (<see cref="PartPlan.Build"/>): each with its content type from the part table, no relationships, and no
    /// source, so that the plan writes it from the model. The slide parts and the presentation part relate to them through <see cref="PlanSlideRelationships"/> and
    /// <see cref="PresentationTargets"/>; a part that nothing relates to is dropped by the plan.
    /// </summary>
    /// <returns>The candidates, in the order of <see cref="Parts"/>.</returns>
    public ImmutableArray<PartPlanEntry> CreateEntries()
    {
        ImmutableArray<PartPlanEntry>.Builder entries = ImmutableArray.CreateBuilder<PartPlanEntry>(_parts.Count);
        foreach (PartName name in Parts)
        {
            (PartKind kind, Slide? slide) = _parts[name];
            var part = new PlannedPart(name, PptxPartTable.Get(kind).ContentTypes[0], []);
            entries.Add(new PartPlanEntry(part, kind) { ElementRef = slide is null ? null : "slide:" + slide.PageId.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }

        return entries.ToImmutable();
    }

    /// <summary>
    /// Writes the content of a comment part of the plan: the legacy or modern comments of a slide, or an authors part (spec 07 sections 5.4 and 5.5).
    /// </summary>
    /// <param name="part">The name of the part in the saved package.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partNode">The node that holds what was preserved on the list of the part itself (<see cref="PreservedXmlRecorder"/> target of the read), or <see langword="null"/> for none.</param>
    /// <param name="conformance">The conformance class that values are formatted for: Transitional, Strict or the first edition of ECMA-376.</param>
    /// <returns><see langword="true"/> when the part is a comment part of the plan and was written; <see langword="false"/> otherwise, with nothing written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public bool TryWritePart(PartName part, Stream output, OperationScope scope, ModelNode? partNode = null, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        if (!_parts.TryGetValue(part, out (PartKind Kind, Slide? Slide) found))
        {
            return false;
        }

        using var writer = new PptxXmlWriter(output, scope, part.Value, conformance);
        var emitter = new PreservedXmlEmitter(scope, null, part.Value);
        switch (found.Kind)
        {
            case PartKind.LegacyComments:
                LegacyCommentsMapper.Write(writer, emitter, found.Slide!, partNode);
                break;
            case PartKind.ModernComments:
                ModernCommentsMapper.Write(writer, emitter, found.Slide!, partNode);
                break;
            case PartKind.CommentAuthors:
                LegacyCommentAuthorsMapper.Write(writer, emitter, _presentation, partNode);
                break;
            default:
                ModernAuthorsMapper.Write(writer, emitter, _presentation, partNode);
                break;
        }

        return true;
    }

    // A relationship of a comment type to a part other than the planned one is stale.
    private static ImmutableArray<Relationship> Prune(ImmutableArray<Relationship> relationships, SlideCommentParts parts)
    {
        ImmutableArray<Relationship>.Builder? kept = null;
        foreach (Relationship relationship in relationships)
        {
            PartKind kind = CommentPartsWiring.KindOf(relationship);
            if (relationship.TargetMode != TargetMode.Internal || kind is not (PartKind.LegacyComments or PartKind.ModernComments))
            {
                continue;
            }

            PartName? planned = kind == PartKind.LegacyComments ? parts.LegacyPart : parts.ModernPart;
            if (planned is null || relationship.ResolvedTarget != planned)
            {
                kept ??= relationships.ToBuilder();
                _ = kept.Remove(relationship);
            }
        }

        return kept is null ? relationships : kept.ToImmutable();
    }
}

/// <summary>
/// Wires the comment parts of a presentation into a PPTX save (T07.16.06; spec 07 SR-DOM-055, FR-DOM-170; spec 21 sections 6.4 and 6.5): converts the comments to the
/// storage that the presentation asks for, names the comment parts with the part name allocator, relates the presentation part to the authors parts and each slide part to
/// its comment parts, and writes the <c>p188:commentRel</c> extension of the slide.
/// </summary>
/// <remarks>
/// <para>
/// <b>Storage (FR-DOM-170).</b> <see cref="Plan"/> first calls <see cref="CommentStorageConverter.Convert"/> with the storage of the save, which for
/// <see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/> switches the comments of the other storage (reporting <c>PS0721</c> once for each slide that loses
/// data) and for <see cref="CommentStorage.AsLoaded"/> changes nothing. It then gives the comments and authors the keys that their parts need (<see cref="LegacyCommentsMapper.EnsureLegacyKeys"/>,
/// <see cref="ModernCommentsMapper.EnsureIds(Slide)"/>), so that the order in which the parts are written does not matter. The conversion changes the presentation, as the writers of
/// chapter 07 specify; it covers every slide, also those that a save of selected slides leaves out.
/// </para>
/// <para>
/// <b>Parts.</b> A slide with comments that are stored as legacy has a legacy comments part, one with modern comments a modern comments part, and one with both has both. A slide
/// whose part the file had (a relationship of that kind to a part that no other slide takes) keeps the part name; any other gets a name from the
/// <see cref="PartNameAllocator"/>, in slide order (<c>Preserve</c>; for <c>Normalize</c> the caller gives an allocator that holds no comment part name and no existing relationships,
/// which numbers the parts from one in slide order). The authors parts have fixed names. The legacy authors part is written when a legacy comment exists, the modern one when
/// a modern comment exists; for a presentation without comments, when the file had the part, and otherwise, for a presentation that has authors, the part of the storage that
/// <see cref="Presentation.ResolveCommentStorage"/> gives, so that the authors survive a save. An author that the part needs and has no key of its storage gets one.
/// </para>
/// <para>
/// <b>Relationships.</b> The slide part relates to its comment parts with <see cref="CommentPartsPlan.PlanSlideRelationships"/>, the presentation part with the targets of
/// <see cref="CommentPartsPlan.PresentationTargets"/>. The <c>p188:commentRel</c> extension of <c>p:sld</c> is the row of the extension table that this class registers
/// (<see cref="PptxExtensions.Default"/>): on the read it consumes the extension, because the part graph follows the relationship itself and a copy of the identifier would go
/// stale, and on the write it writes <c>p188:commentRel@r:id</c> with the identifier that <see cref="CommentPartsPlan.PlanSlideRelationships"/> planned, declaring <c>p188</c> on the element,
/// as PowerPoint does. The identifier is kept for the slide in a table that does not keep the slide alive; a slide that was not planned writes no extension.
/// </para>
/// </remarks>
internal static class CommentPartsWiring
{
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // The identifier of the relationship to the modern comments part of each slide, as the last plan gave it.
    private static readonly ConditionalWeakTable<Slide, string> s_commentRelationships = new();

    /// <summary>
    /// Plans the comment parts of a save (see the remarks of the class).
    /// </summary>
    /// <param name="presentation">The presentation to save.</param>
    /// <param name="slides">The slides that the save writes, in the order of the presentation: every slide, or the selection of <c>SaveOptions.Slides</c>.</param>
    /// <param name="storage">The comment storage of the save, <see cref="PptxSaveSettings.CommentStorage"/>.</param>
    /// <param name="names">The part name allocator of the save, which holds the names of the loaded parts (<see cref="PartNameAllocator.Reserve"/>) under <c>Preserve</c>.</param>
    /// <param name="existingSlideRelationships">
    /// The relationships of the part of a slide in the source package with their internal targets resolved, which tell the comment parts that the file had, or <see langword="null"/> for none;
    /// a slide of a presentation that was not loaded has none.
    /// </param>
    /// <param name="existingPresentationRelationships">The relationships of the presentation part in the source package, resolved, or <c>default</c> for none.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/>, <paramref name="slides"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="storage"/> is not a defined <see cref="CommentStorage"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slides"/> holds a slide that is not a slide of the presentation, or a slide twice.</exception>
    public static CommentPartsPlan Plan(
        Presentation presentation,
        IReadOnlyList<Slide> slides,
        CommentStorage storage,
        PartNameAllocator names,
        Func<Slide, ImmutableArray<Relationship>>? existingSlideRelationships = null,
        ImmutableArray<Relationship> existingPresentationRelationships = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(names);
        CheckSlides(presentation, slides);

        int converted = CommentStorageConverter.Convert(presentation, storage);
        _ = LegacyCommentsMapper.EnsureLegacyKeys(presentation);
        foreach (Slide slide in slides)
        {
            ModernCommentsMapper.EnsureIds(slide);
        }

        // The parts that the file had are reserved first, so that no new part takes a name that a later slide keeps.
        var reused = new List<(PartName? Legacy, PartName? Modern)>(slides.Count);
        var claimed = new HashSet<PartName>();
        foreach (Slide slide in slides)
        {
            ImmutableArray<Relationship> existing = existingSlideRelationships?.Invoke(slide) ?? default;
            PartName? legacy = LegacyCommentsMapper.HasComments(slide) ? FindExisting(existing, PartKind.LegacyComments, claimed, names) : null;
            PartName? modern = ModernCommentsMapper.HasComments(slide) ? FindExisting(existing, PartKind.ModernComments, claimed, names) : null;
            reused.Add((legacy, modern));
        }

        ImmutableArray<SlideCommentParts>.Builder planned = ImmutableArray.CreateBuilder<SlideCommentParts>(slides.Count);
        bool anyLegacy = false;
        bool anyModern = false;
        for (int i = 0; i < slides.Count; i++)
        {
            Slide slide = slides[i];
            PartName? legacy = null;
            PartName? modern = null;
            if (LegacyCommentsMapper.HasComments(slide))
            {
                legacy = reused[i].Legacy ?? names.Allocate(PartKind.LegacyComments);
                anyLegacy = true;
            }

            if (ModernCommentsMapper.HasComments(slide))
            {
                modern = reused[i].Modern ?? names.AllocateModernComment(slide.PageId);
                anyModern = true;
            }

            planned.Add(new SlideCommentParts(slide, legacy, modern));
        }

        (bool wantLegacy, bool wantModern) = ChooseAuthorsParts(presentation, anyLegacy, anyModern, existingPresentationRelationships);
        PartName? authors = wantLegacy && LegacyCommentAuthorsMapper.HasAuthors(presentation) ? FixedName(names, PartKind.CommentAuthors) : null;
        PartName? modernAuthors = wantModern && ModernAuthorsMapper.HasAuthors(presentation) ? FixedName(names, PartKind.ModernAuthors) : null;
        return new CommentPartsPlan(presentation, planned.ToImmutable(), authors, modernAuthors, converted);
    }

    /// <summary>
    /// Tells whether a slide has the relationship to its modern comments part that <c>p188:commentRel</c> carries: the slide was planned with a modern comments part
    /// (<see cref="CommentPartsPlan.PlanSlideRelationships"/>). The presence delegate of the extension row.
    /// </summary>
    /// <param name="owner">The owner of the extension list: the slide.</param>
    /// <returns><see langword="true"/> when the extension is to be written.</returns>
    internal static bool HasCommentRelationship(object owner)
    {
        return owner is Slide slide && s_commentRelationships.TryGetValue(slide, out _);
    }

    /// <summary>
    /// Writes the content of the <c>p:ext</c> of the comment relationship: <c>p188:commentRel@r:id</c> (SR-DOM-055, [MS-PPTX] 2.2.10). The root of the part declares <c>r</c>; the
    /// element declares <c>p188</c> itself, which is where PowerPoint declares it.
    /// </summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The slide.</param>
    internal static void WriteCommentRelationship(PptxXmlWriter writer, object owner)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (owner is Slide slide && s_commentRelationships.TryGetValue(slide, out string? id))
        {
            // Written through the framework writer, whose scope resolves the prefixes: the root of a slide does not declare p188.
            writer.Writer.WriteStartElement("p188", "commentRel", P188);
            writer.Writer.WriteAttributeString("r", "id", Relationships, id);
            writer.Writer.WriteEndElement();
        }
    }

    /// <summary>
    /// Reads the <c>p:ext</c> of the comment relationship and drops it: the part graph follows the relationship from the slide part, so the slide does not keep the identifier,
    /// which the write plans again. The extension is read as raw XML so that its content in a namespace the reader does not understand is not reported as unknown.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The slide.</param>
    internal static void ReadCommentRelationship(PptxReadContext context, PptxPartReader reader, object owner)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.ReadRawElement(out _);
    }

    internal static void SetCommentRelationship(Slide slide, string? id)
    {
        _ = s_commentRelationships.Remove(slide);
        if (id is not null)
        {
            s_commentRelationships.Add(slide, id);
        }
    }

    internal static PartKind KindOf(Relationship relationship)
    {
        return PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) ? row.Kind : PartKind.Unknown;
    }

    private static void CheckSlides(Presentation presentation, IReadOnlyList<Slide> slides)
    {
        var seen = new HashSet<Slide>(ReferenceEqualityComparer.Instance);
        foreach (Slide slide in slides)
        {
            ArgumentNullException.ThrowIfNull(slide, nameof(slides));
            int index = slide.Index;
            if (index < 0 || index >= presentation.Slides.Count || !ReferenceEquals(presentation.Slides[index], slide))
            {
                throw new ArgumentException("A slide is not a slide of the presentation that is saved.", nameof(slides));
            }

            if (!seen.Add(slide))
            {
                throw new ArgumentException("A slide is listed twice.", nameof(slides));
            }
        }
    }

    // The first relationship of a comment kind to a part that no other slide has taken; its name is reserved.
    private static PartName? FindExisting(ImmutableArray<Relationship> relationships, PartKind kind, HashSet<PartName> claimed, PartNameAllocator names)
    {
        if (relationships.IsDefaultOrEmpty)
        {
            return null;
        }

        foreach (Relationship relationship in relationships)
        {
            if (relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } target
                && KindOf(relationship) == kind
                && claimed.Add(target))
            {
                _ = names.Reserve(target);
                return target;
            }
        }

        return null;
    }

    // Which authors parts the save writes (see the remarks of the class); an author that a part needs gets the key of its storage.
    private static (bool Legacy, bool Modern) ChooseAuthorsParts(Presentation presentation, bool anyLegacy, bool anyModern, ImmutableArray<Relationship> existing)
    {
        if (anyLegacy || anyModern)
        {
            return (anyLegacy, anyModern);
        }

        bool hadLegacy = false;
        bool hadModern = false;
        if (!existing.IsDefaultOrEmpty)
        {
            foreach (Relationship relationship in existing)
            {
                PartKind kind = KindOf(relationship);
                hadLegacy |= kind == PartKind.CommentAuthors;
                hadModern |= kind == PartKind.ModernAuthors;
            }
        }

        if (!hadLegacy && !hadModern && presentation.CommentAuthors.Count > 0)
        {
            bool legacy = presentation.ResolveCommentStorage(CommentStorage.AsLoaded) == CommentStorage.Legacy;
            hadLegacy = legacy;
            hadModern = !legacy;
            foreach (CommentAuthor author in presentation.CommentAuthors)
            {
                if (legacy)
                {
                    _ = presentation.CommentAuthors.EnsureLegacyId(author);
                }
                else
                {
                    _ = presentation.CommentAuthors.EnsureModernId(author);
                }
            }
        }

        return (hadLegacy, hadModern);
    }

    private static PartName FixedName(PartNameAllocator names, PartKind kind)
    {
        var name = PartName.Parse(PptxPartTable.Get(kind).NamePattern!);
        return names.Contains(name) ? name : names.Allocate(kind);
    }
}
