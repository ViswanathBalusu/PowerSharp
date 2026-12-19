// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>What <see cref="HandoutMasterPartMapper.Read"/> found besides the handout master it filled: what the save needs, and the theme part.</summary>
internal sealed class HandoutMasterPartReadResult
{
    internal HandoutMasterPartReadResult(PagePartLayout layout, PartGraphNode? themePart)
    {
        Layout = layout;
        ThemePart = themePart;
    }

    /// <summary>Gets what the save of the part needs besides the model (<see cref="PageWriteOptions.Layout"/>).</summary>
    public PagePartLayout Layout { get; }

    /// <summary>
    /// Gets the part of the handout master's theme (its <c>theme</c> relationship, FR-PPTX-136), which the theme reader of chapter 08 reads into
    /// <see cref="HandoutMaster.Theme"/>, or <see langword="null"/> when the handout master has none: it then keeps the default theme, which the theme repairs of
    /// chapter 08 report (PS0801).
    /// </summary>
    public PartGraphNode? ThemePart { get; }
}

/// <summary>
/// Reads and writes handout-master parts, <c>p:handoutMaster</c> (spec 21 section 5.5, FR-PPTX-136, SR-PPTX-033; spec 07 SR-DOM-023): <c>p:cSld</c> and the hand-offs
/// of <c>p:clrMap</c> (chapter 08) and <c>p:hf</c> (chapter 07) through <see cref="CommonSlideDataMapper"/>, and the required relationship to the theme.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content.</b> <c>p:handoutMaster</c> has no attributes of its own and, unlike the notes master, no text style: the attributes the reader finds on the root are
/// preserved, and so is a <c>p:notesStyle</c> that a damaged file puts here, as an unknown element. <c>p:hf</c> is mapped into <see cref="HandoutMaster.HeaderFooter"/>
/// by <see cref="HeaderFooterMapper"/> (T07.06.05); while the row of <c>p:clrMap</c> is a placeholder its element is preserved at its slot and written back in the order of SR-PPTX-033.
/// </para>
/// <para>
/// <b>Theme.</b> The theme part is the theme reader's (chapter 08, T08.01.05): the read returns it as <see cref="HandoutMasterPartReadResult.ThemePart"/> and
/// <see cref="PlanRelationships"/> relates the saved part to the part of the handout master's theme. The handout master owns its theme (INV-THM-1).
/// </para>
/// <para>
/// <b>Several handout masters.</b> The presentation-part reader keeps the first entry of <c>p:handoutMasterIdLst</c>, reports the others (PS0723) and returns their
/// parts (<see cref="PresentationPartReadResult.ExtraMasterParts"/>) for the loader to keep as preserved parts; this mapper reads the part of the first entry only.
/// A handout master that no notes slide needs is not repaired when missing: a presentation has none by default.
/// </para>
/// </remarks>
internal static class HandoutMasterPartMapper
{
    /// <summary>Reads a handout-master part into a handout master.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root; on return it is on the end tag of the root.</param>
    /// <param name="master">The handout master, as the presentation-part reader made it: its shape tree holds no shapes.</param>
    /// <param name="part">The handout-master part, as a node of the part graph, whose relationships lead to the theme.</param>
    /// <param name="options">The options of the read, or <see langword="null"/> for <see cref="PageReadOptions.Default"/>.</param>
    /// <returns>What the save needs, and the theme part.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not <c>p:handoutMaster</c>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="System.Xml.XmlException">The part is not well-formed.</exception>
    public static HandoutMasterPartReadResult Read(PptxReadContext context, PptxPartReader reader, HandoutMaster master, PartGraphNode part, PageReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(part);
        PagePartLayout layout = CommonSlideDataMapper.Read(context, reader, master, PageSchema.HandoutMaster, static _ => { }, options);
        return new HandoutMasterPartReadResult(layout, CommonSlideDataMapper.FindRelated(part, PartKind.Theme));
    }

    /// <summary>Writes a handout-master part.</summary>
    /// <param name="master">The handout master.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="options">The options of the write, with the layout of the read for a handout master that was read; <see langword="null"/> for <see cref="PageWriteOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The shape tree holds content that its writer cannot write yet.</exception>
    public static void Write(HandoutMaster master, Stream output, OperationScope scope, string partName, PageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(master);
        CommonSlideDataMapper.Write(master, PageSchema.HandoutMaster, static _ => { }, output, scope, partName, options);
    }

    /// <summary>
    /// Gives a handout-master part its relationship to its theme (FR-PPTX-136): one that exists to the same target keeps its identifier, and a new one is appended
    /// with the next free identifier. A relationship to another theme part is dropped: nothing refers to it. Every other relationship is kept as it is.
    /// </summary>
    /// <param name="relationships">The relationships of the handout-master part so far, with their internal targets resolved to the names of the saved package; empty for a new part.</param>
    /// <param name="masterPart">The name of the handout-master part in the saved package.</param>
    /// <param name="themePart">The name of the part of the handout master's theme in the saved package.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public static ImmutableArray<Relationship> PlanRelationships(ImmutableArray<Relationship> relationships, PartName masterPart, PartName themePart)
    {
        return NotesMasterPartMapper.PlanThemeRelationship(relationships, masterPart, themePart);
    }
}
