// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>What <see cref="NotesSlidePartMapper.Read"/> found besides the notes slide it filled: what the save needs, and the parts the notes slide relates to.</summary>
internal sealed class NotesSlidePartReadResult
{
    internal NotesSlidePartReadResult(PagePartLayout layout, PartGraphNode? slidePart, PartGraphNode? notesMasterPart)
    {
        Layout = layout;
        SlidePart = slidePart;
        NotesMasterPart = notesMasterPart;
    }

    /// <summary>Gets what the save of the part needs besides the model (<see cref="PageWriteOptions.Layout"/>).</summary>
    public PagePartLayout Layout { get; }

    /// <summary>Gets the part of the slide that the notes slide relates to (its <c>slide</c> relationship), or <see langword="null"/> when it has none.</summary>
    public PartGraphNode? SlidePart { get; }

    /// <summary>Gets the part of the notes master that the notes slide relates to, or <see langword="null"/> when it has none (the loader repairs it, PS0711).</summary>
    public PartGraphNode? NotesMasterPart { get; }
}

/// <summary>
/// Reads and writes notes-slide parts, <c>p:notes</c> (spec 21 section 5.3, FR-PPTX-135, SR-PPTX-033, SR-PPTX-035; spec 07 SR-DOM-023): the attributes
/// <c>showMasterSp</c> and <c>showMasterPhAnim</c> (default true), <c>p:cSld</c> and the hand-offs through <see cref="CommonSlideDataMapper"/>
/// (<c>p:clrMapOvr</c> to chapter 08), and the relationships to the slide and to the notes master.
/// </summary>
/// <remarks>
/// The model links a notes slide to its slide in T07.11.01; until then the loader makes the <see cref="NotesSlide"/>, the read fills it and returns the parts it relates
/// to, and the loader pairs it with the slide whose <see cref="SlidePartReadResult.NotesPart"/> is this part. A notes slide without a notes master is the loader's to
/// repair (PS0711, T21.04.05).
/// </remarks>
internal static class NotesSlidePartMapper
{
    private const string ShowMasterShapes = "showMasterSp";
    private const string ShowMasterPlaceholderAnimations = "showMasterPhAnim";

    private static readonly string s_slideRelationshipType = PptxPartTable.Get(PartKind.Slide).RelationshipTypes[0];
    private static readonly string s_notesMasterRelationshipType = PptxPartTable.Get(PartKind.NotesMaster).RelationshipTypes[0];

    /// <summary>Reads a notes-slide part into a notes slide.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root; on return it is on the end tag of the root.</param>
    /// <param name="notes">The notes slide, new: its shape tree holds no shapes.</param>
    /// <param name="part">The notes-slide part, as a node of the part graph, whose relationships lead to the slide and the notes master.</param>
    /// <param name="options">The options of the read, or <see langword="null"/> for <see cref="PageReadOptions.Default"/>.</param>
    /// <returns>What the save needs, and the related parts.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not <c>p:notes</c>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="System.Xml.XmlException">The part is not well-formed.</exception>
    public static NotesSlidePartReadResult Read(PptxReadContext context, PptxPartReader reader, NotesSlide notes, PartGraphNode part, PageReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(part);
        PagePartLayout layout = CommonSlideDataMapper.Read(context, reader, notes, PageSchema.Notes, values => ReadRootAttributes(values, notes), options);
        return new NotesSlidePartReadResult(
            layout,
            CommonSlideDataMapper.FindRelated(part, PartKind.Slide),
            CommonSlideDataMapper.FindRelated(part, PartKind.NotesMaster));
    }

    /// <summary>Writes a notes-slide part.</summary>
    /// <param name="notes">The notes slide.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="options">The options of the write, with the layout of the read for a notes slide that was read; <see langword="null"/> for <see cref="PageWriteOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The shape tree holds content that its writer cannot write yet.</exception>
    public static void Write(NotesSlide notes, Stream output, OperationScope scope, string partName, PageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(notes);
        CommonSlideDataMapper.Write(notes, PageSchema.Notes, writer => WriteRootAttributes(writer, notes), output, scope, partName, options);
    }

    /// <summary>
    /// Gives a notes-slide part its relationships to its slide and to the notes master (SR-PPTX-035): one that exists to the same target keeps its identifier, and a
    /// new one is appended with the next free identifier.
    /// </summary>
    /// <param name="relationships">The relationships of the notes-slide part as planned so far.</param>
    /// <param name="notesPart">The name of the notes-slide part in the saved package.</param>
    /// <param name="slidePart">The name of the part of its slide.</param>
    /// <param name="notesMasterPart">The name of the part of the notes master.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public static ImmutableArray<Relationship> PlanRelationships(ImmutableArray<Relationship> relationships, PartName notesPart, PartName slidePart, PartName notesMasterPart)
    {
        ImmutableArray<Relationship> planned = CustomerDataMapper.EnsureRelationship(relationships, s_notesMasterRelationshipType, notesPart, notesMasterPart, out _);
        return CustomerDataMapper.EnsureRelationship(planned, s_slideRelationshipType, notesPart, slidePart, out _);
    }

    // SR-DOM-023.
    private static void ReadRootAttributes(PptxValueReader values, NotesSlide notes)
    {
        if (values.TryReadBoolean(ShowMasterShapes, out bool flag))
        {
            notes.ShowMasterShapes = flag;
        }

        if (values.TryReadBoolean(ShowMasterPlaceholderAnimations, out flag))
        {
            notes.ShowMasterPlaceholderAnimations = flag;
        }
    }

    // In the order of CT_NotesSlide, each left out at its default.
    private static void WriteRootAttributes(PptxXmlWriter writer, NotesSlide notes)
    {
        writer.WriteBoolean(ShowMasterShapes, notes.ShowMasterShapes, omitWhen: true);
        writer.WriteBoolean(ShowMasterPlaceholderAnimations, notes.ShowMasterPlaceholderAnimations, omitWhen: true);
    }
}
