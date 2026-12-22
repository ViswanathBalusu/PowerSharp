// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>Which kind of element holds a hyperlink, which decides the name of the hover element (spec 07 SR-DOM-080).</summary>
internal enum HyperlinkOwnerKind
{
    /// <summary>A shape: <c>p:cNvPr</c> holds <c>a:hlinkClick</c> and <c>a:hlinkHover</c>.</summary>
    Shape = 0,

    /// <summary>A text run, text field, line break or end-of-paragraph property set: <c>a:rPr</c> holds <c>a:hlinkClick</c> and <c>a:hlinkMouseOver</c>.</summary>
    Text,
}

/// <summary>What <see cref="HyperlinkMapper.Read"/> found in one hyperlink element.</summary>
/// <param name="Link">The hyperlink; <see cref="Hyperlink.None"/> (possibly with attributes) for a link that does nothing, never <see langword="null"/>.</param>
/// <param name="Extensions">
/// The <c>a:ext</c> elements of the element's extension list that the mapper does not model, each as the raw XML of the file in file order. A
/// <see cref="Hyperlink"/> has no place for them, so the node that owns the slot keeps them and gives them back to
/// <see cref="HyperlinkMapper.Write"/> (AP2). Empty when there are none.
/// </param>
internal readonly record struct HyperlinkRead(Hyperlink Link, ImmutableArray<string> Extensions);

/// <summary>
/// What the reader of a hyperlink needs from the part that holds it: its relationships and the model objects and bytes that they lead to (spec 21 section
/// 6.1, SR-DOM-081, SR-DOM-083). The part reader of the owner chapter implements it over the part graph of the load.
/// </summary>
internal interface IHyperlinkReadHost
{
    /// <summary>Gets a relationship of the part that is being read.</summary>
    /// <param name="id">The <c>r:id</c> or <c>r:embed</c> value, as written.</param>
    /// <returns>The relationship, or <see langword="null"/> when the part has none with that identifier, which includes a relationship that the load dropped (PS2104).</returns>
    Relationship? GetRelationship(string id);

    /// <summary>Gets the slide of the presentation that a part holds.</summary>
    /// <param name="part">The part that an internal relationship of type slide leads to.</param>
    /// <returns>The slide, or <see langword="null"/> when the part is not a slide of the presentation (it was dropped, or is another kind of part).</returns>
    Slide? FindSlide(PartName part);

    /// <summary>Gets a custom show of the presentation by its identifier.</summary>
    /// <param name="id">The <c>id</c> parameter of the action.</param>
    /// <returns>The custom show, or <see langword="null"/> when the presentation has none with that identifier.</returns>
    CustomShow? FindCustomShow(uint id);

    /// <summary>Reads the data of the audio part that a relationship leads to. The implementation sizes the read against the limits of the operation.</summary>
    /// <param name="relationship">The relationship of the sound.</param>
    /// <param name="wav">The data when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the relationship leads to an audio part with data.</returns>
    bool TryReadAudio(Relationship relationship, out ReadOnlyMemory<byte> wav);
}

/// <summary>
/// What the writer of a hyperlink needs from the part that holds it: relationships to add and the identity of the model objects it refers to (spec 21 section
/// 6.1, SR-DOM-081, SR-DOM-083). A relationship that two hyperlinks of the part share is added once.
/// </summary>
internal interface IHyperlinkWriteHost
{
    /// <summary>Adds, or finds, the external hyperlink relationship (<c>TargetMode="External"</c>) to a target.</summary>
    /// <param name="target">The target exactly as the model holds it.</param>
    /// <returns>The identifier of the relationship.</returns>
    string AddExternalRelationship(string target);

    /// <summary>Adds, or finds, the internal slide relationship to the part of a slide.</summary>
    /// <param name="slide">The slide that the link jumps to.</param>
    /// <returns>The identifier of the relationship, or <see langword="null"/> when the save does not write the slide (the link is then written as no action, FR-PPTX-009).</returns>
    string? AddSlideRelationship(Slide slide);

    /// <summary>Gets the identifier that the file stores for a custom show.</summary>
    /// <param name="show">The custom show that the link starts.</param>
    /// <returns>The identifier, or <see langword="null"/> when the save does not write the custom show (the link is then written as no action, FR-PPTX-009).</returns>
    uint? GetCustomShowId(CustomShow show);

    /// <summary>Adds, or finds, the internal audio relationship to the part that holds the data of a sound, creating the part when it does not exist.</summary>
    /// <param name="sound">The sound.</param>
    /// <returns>The identifier of the relationship.</returns>
    string AddAudioRelationship(HyperlinkSound sound);

    /// <summary>
    /// Gets the cleanup of the macro links of a save that drops the VBA project (FR-PPTX-120), or <see langword="null"/> when macros are kept. <see cref="HyperlinkMapper.Write"/> uses it when
    /// its caller gives no cleanup of its own, so that the shape and text writers need not know about macros.
    /// </summary>
    MacroHyperlinkCleanup? MacroCleanup => null;
}
