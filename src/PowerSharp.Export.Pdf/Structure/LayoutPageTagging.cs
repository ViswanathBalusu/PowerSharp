// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Graphics.Tags;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>
/// What the PDF export adds to the tags of pages that show slides as pictures (spec 27 FR-PDF-345, FR-PDF-346). Scene construction tags
/// each slide image as a figure with the slide as its alternate text, the notes as paragraphs and the headers, footers and numbers of the
/// page as artifacts; the notes are then gathered in one element here.
/// </summary>
internal static class LayoutPageTagging
{
    /// <summary>The title of the section of notes in PDF 1.x, which has no <c>Aside</c>.</summary>
    public const string NotesTitle = "Notes";

    /// <summary>
    /// Puts everything on a notes page but the image of the slide into one element: an <c>Aside</c> in PDF 2.0, a <c>Sect</c> titled
    /// <c>Notes</c> before. A page without notes is left as it is. Call it right after the page is written.
    /// </summary>
    /// <param name="structure">The structure of the document.</param>
    public static void GatherNotes(PdfStructureBuilder structure)
    {
        if (structure.PageElement is not { } page)
        {
            return;
        }

        List<StructureKid> notes = page.Kids.FindAll(static kid => kid.Element is { Role: not (StructureRole.Figure or StructureRole.Annot) });
        if (notes.Count == 0)
        {
            return;
        }

        StructureTag tag = structure.IsPdf20 ? new StructureTag(StructureRole.Sect) : new StructureTag(StructureRole.Sect, title: NotesTitle);
        var gathered = new PdfStructureElement(tag, page, structure.PageIndex)
        {
            ElementRef = notes[0].Element!.ElementRef,
            TypeName = structure.IsPdf20 ? "Aside" : null,
        };
        int first = page.Kids.IndexOf(notes[0]);
        _ = page.Kids.RemoveAll(static kid => kid.Element is { Role: not (StructureRole.Figure or StructureRole.Annot) });
        page.Kids.Insert(first, new StructureKid(gathered));
        foreach (StructureKid kid in notes)
        {
            kid.Element!.Parent = gathered;
            gathered.Kids.Add(kid);
        }
    }
}
