// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Tags;

/// <summary>
/// The role of a <see cref="StructureTag"/>: the logical structure element that the tagged content is part of (spec 03 section 4.8;
/// ISO 32000-2 section 14.8.4 standard structure types, WAI-ARIA and HTML elements for the HTML export).
/// </summary>
/// <remarks>
/// The numeric values are stable; they are stored in the binary encoding (docs/formats/psdl.md, the <c>StructureRole</c> enumeration). The
/// roles <see cref="Link"/> and <see cref="Annot"/> of FR-DLS-104 follow <see cref="Note"/>.
/// </remarks>
public enum StructureRole
{
    /// <summary>The root element of a page or document.</summary>
    Document = 0,

    /// <summary>A part of a document, for example a group of slides.</summary>
    Part = 1,

    /// <summary>A section, for example the content of one slide.</summary>
    Sect = 2,

    /// <summary>A heading of level 1.</summary>
    H1 = 3,

    /// <summary>A heading of level 2.</summary>
    H2 = 4,

    /// <summary>A heading of level 3.</summary>
    H3 = 5,

    /// <summary>A heading of level 4.</summary>
    H4 = 6,

    /// <summary>A heading of level 5.</summary>
    H5 = 7,

    /// <summary>A heading of level 6.</summary>
    H6 = 8,

    /// <summary>A paragraph.</summary>
    P = 9,

    /// <summary>An inline span of text.</summary>
    Span = 10,

    /// <summary>A list.</summary>
    L = 11,

    /// <summary>A list item.</summary>
    LI = 12,

    /// <summary>The label of a list item, for example its bullet or number.</summary>
    Lbl = 13,

    /// <summary>The body of a list item.</summary>
    LBody = 14,

    /// <summary>A table.</summary>
    Table = 15,

    /// <summary>A table row.</summary>
    TR = 16,

    /// <summary>A table header cell.</summary>
    TH = 17,

    /// <summary>A table data cell.</summary>
    TD = 18,

    /// <summary>A figure such as a picture, a chart or a drawing.</summary>
    Figure = 19,

    /// <summary>A caption of a figure or a table.</summary>
    Caption = 20,

    /// <summary>A mathematical formula; its <see cref="StructureTag.AssociatedContent"/> may carry the MathML of the formula (FR-DLS-101).</summary>
    Formula = 21,

    /// <summary>A note, for example a footnote or the notes of a slide.</summary>
    Note = 22,

    /// <summary>A link: content that a <c>Link</c> command makes active (the PDF/UA <c>Link</c> structure element, an HTML <c>a</c> element; FR-DLS-104).</summary>
    Link = 23,

    /// <summary>An annotation such as a comment or a widget (the PDF/UA <c>Annot</c> structure element; FR-DLS-104).</summary>
    Annot = 24,
}
