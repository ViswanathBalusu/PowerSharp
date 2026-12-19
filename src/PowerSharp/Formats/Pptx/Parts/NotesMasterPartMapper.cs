// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>What <see cref="NotesMasterPartMapper.Read"/> found besides the notes master it filled: what the save needs, and the theme part.</summary>
internal sealed class NotesMasterPartReadResult
{
    internal NotesMasterPartReadResult(PagePartLayout layout, PartGraphNode? themePart)
    {
        Layout = layout;
        ThemePart = themePart;
    }

    /// <summary>Gets what the save of the part needs besides the model (<see cref="PageWriteOptions.Layout"/>).</summary>
    public PagePartLayout Layout { get; }

    /// <summary>
    /// Gets the part of the notes master's theme (its <c>theme</c> relationship, FR-PPTX-136), which the theme reader of chapter 08 reads into
    /// <see cref="NotesMaster.Theme"/>, or <see langword="null"/> when the notes master has none: it then keeps the default theme, which the theme repairs of
    /// chapter 08 report (PS0801).
    /// </summary>
    public PartGraphNode? ThemePart { get; }
}

/// <summary>
/// Reads and writes notes-master parts, <c>p:notesMaster</c> (spec 21 section 5.5, FR-PPTX-136, SR-PPTX-033; spec 07 SR-DOM-023): <c>p:cSld</c> and the hand-offs of
/// <c>p:clrMap</c> (chapter 08), <c>p:hf</c> (chapter 07) and <c>p:notesStyle</c> (chapter 11) through <see cref="CommonSlideDataMapper"/>, the required relationship
/// to the theme, and the repair PS0711 for notes slides without a notes master.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content.</b> <c>p:notesMaster</c> has no attributes of its own: the attributes the reader finds on the root are preserved. <c>p:hf</c> is mapped into
/// <see cref="NotesMaster.HeaderFooter"/> by <see cref="HeaderFooterMapper"/> (T07.06.05); while the rows of <c>p:clrMap</c> and <c>p:notesStyle</c> are placeholders their elements are preserved
/// at their slots and written back in the order of SR-PPTX-033.
/// </para>
/// <para>
/// <b>Theme.</b> The theme part is the theme reader's (chapter 08, T08.01.05): the read returns it as <see cref="NotesMasterPartReadResult.ThemePart"/> and
/// <see cref="PlanRelationships"/> relates the saved part to the part of the notes master's theme. The notes master owns its theme (INV-THM-1).
/// </para>
/// <para>
/// <b>Several notes masters.</b> The presentation-part reader keeps the first entry of <c>p:notesMasterIdLst</c>, reports the others (PS0723) and returns their parts
/// (<see cref="PresentationPartReadResult.ExtraMasterParts"/>) for the loader to keep as preserved parts; this mapper reads the part of the first entry only.
/// </para>
/// </remarks>
internal static class NotesMasterPartMapper
{
    private static readonly string s_themeRelationshipType = PptxPartTable.Get(PartKind.Theme).RelationshipTypes[0];

    /// <summary>Reads a notes-master part into a notes master.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root; on return it is on the end tag of the root.</param>
    /// <param name="master">The notes master, as the presentation-part reader made it: its shape tree holds no shapes.</param>
    /// <param name="part">The notes-master part, as a node of the part graph, whose relationships lead to the theme.</param>
    /// <param name="options">The options of the read, or <see langword="null"/> for <see cref="PageReadOptions.Default"/>.</param>
    /// <returns>What the save needs, and the theme part.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not <c>p:notesMaster</c>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="System.Xml.XmlException">The part is not well-formed.</exception>
    public static NotesMasterPartReadResult Read(PptxReadContext context, PptxPartReader reader, NotesMaster master, PartGraphNode part, PageReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(part);
        PagePartLayout layout = CommonSlideDataMapper.Read(context, reader, master, PageSchema.NotesMaster, static _ => { }, options);
        return new NotesMasterPartReadResult(layout, CommonSlideDataMapper.FindRelated(part, PartKind.Theme));
    }

    /// <summary>Writes a notes-master part.</summary>
    /// <param name="master">The notes master.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="options">The options of the write, with the layout of the read for a notes master that was read; <see langword="null"/> for <see cref="PageWriteOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The shape tree holds content that its writer cannot write yet.</exception>
    public static void Write(NotesMaster master, Stream output, OperationScope scope, string partName, PageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(master);
        CommonSlideDataMapper.Write(master, PageSchema.NotesMaster, static _ => { }, output, scope, partName, options);
    }

    /// <summary>
    /// Gives a notes-master part its relationship to its theme (FR-PPTX-136): one that exists to the same target keeps its identifier, and a new one is appended
    /// with the next free identifier. A relationship to another theme part, left from a notes master that took another theme, is dropped: nothing refers to it.
    /// Every other relationship is kept as it is, so that preserved content keeps its target. Nothing in <c>p:notesMaster</c> names the relationship, so the
    /// identifier is not returned.
    /// </summary>
    /// <param name="relationships">The relationships of the notes-master part so far, with their internal targets resolved to the names of the saved package; empty for a new part.</param>
    /// <param name="masterPart">The name of the notes-master part in the saved package.</param>
    /// <param name="themePart">The name of the part of the notes master's theme in the saved package.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public static ImmutableArray<Relationship> PlanRelationships(ImmutableArray<Relationship> relationships, PartName masterPart, PartName themePart)
    {
        return PlanThemeRelationship(relationships, masterPart, themePart);
    }

    /// <summary>
    /// Gives a presentation that has notes slides but no notes master the default notes master, with PS0711 (spec 07 section 8.1), through the reporter of the
    /// operation, as the other repairs of the document model: a load under <see cref="RepairPolicy.Strict"/> fails with it, and the repair log of the load, which
    /// takes the codes of spec 21 section 6.10 only, does not see it. The notes master owns the default theme and has no part, so the save writes a new one.
    /// </summary>
    /// <remarks>
    /// The default content of spec 07 section 6.12 (the slide-image, body, header, date, footer and slide-number placeholders) belongs to the notes master lifecycle
    /// (<c>EnsureNotesMaster</c>, T07.11.03), which stores it as an embedded resource (FR-DOM-321); until it exists the notes master this method creates has an empty
    /// shape tree. <see cref="CreateDefault"/> is the one place to change.
    /// </remarks>
    /// <param name="context">The read context of the load.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="hasNotesSlides">Whether the load found notes slides (notes parts that a slide relates to).</param>
    /// <param name="partName">The name that the diagnostic names, for example that of the first notes-slide part, or <see langword="null"/> to name the new notes master.</param>
    /// <returns>The notes master that was created, or <see langword="null"/> when the presentation has one already or has no notes slides.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static NotesMaster? EnsureForNotesSlides(PptxReadContext context, Presentation presentation, bool hasNotesSlides, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentation);
        if (!hasNotesSlides || presentation.NotesMaster is not null)
        {
            return null;
        }

        string name = partName ?? PptxNames.NotesMaster;
        context.Scope.Diagnostics.Report(DiagnosticDescriptors.NotesMasterCreated, new DiagnosticLocation(PartName: name), default, name);
        NotesMaster master = CreateDefault(presentation);
        _ = presentation.SetNotesMaster(master);
        return master;
    }

    /// <summary>Drops the theme relationships to other targets and ensures the one to the theme; shared by the notes-master and handout-master mappers.</summary>
    /// <param name="relationships">The relationships so far.</param>
    /// <param name="masterPart">The part that owns the relationships.</param>
    /// <param name="themePart">The theme part.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    internal static ImmutableArray<Relationship> PlanThemeRelationship(ImmutableArray<Relationship> relationships, PartName masterPart, PartName themePart)
    {
        ImmutableArray<Relationship> kept = SlideMasterPartMapper.DropStale(relationships, PartKind.Theme, target => target == themePart);
        return CustomerDataMapper.EnsureRelationship(kept, s_themeRelationshipType, masterPart, themePart, out _);
    }

    private static NotesMaster CreateDefault(Presentation presentation)
    {
        return new NotesMaster(presentation);
    }
}
