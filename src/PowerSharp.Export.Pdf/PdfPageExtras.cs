// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Export.Pdf.Attachments;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Objects;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// What a page has besides its picture: the embedded files of the slides it shows, and on pages that are slides the paperclips and comments
/// (spec 27 section 4.18).
/// </summary>
/// <param name="presentation">The presentation.</param>
/// <param name="pages">The pages of the export.</param>
/// <param name="slides">The zero-based indices of the exported slides.</param>
/// <param name="options">The effective options.</param>
internal sealed class PdfPageExtras(Presentation presentation, IReadOnlyList<PageRef> pages, IReadOnlyList<int> slides, PdfExportOptions options)
{
    private readonly int _handouts = pages.Count(static page => page.Kind == ScenePageKind.HandoutPage);
    private EmbeddedFilesWriter? _files;

    /// <summary>Gives the writer the annotations and files of the next page.</summary>
    /// <param name="writer">The document.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <param name="pageHeight">The height of the page in units of default user space.</param>
    /// <param name="userUnit">The points of one unit.</param>
    public void Prepare(PdfDocumentWriter writer, int pageIndex, double pageHeight, double userUnit)
    {
        PageRef page = pages[pageIndex];
        if (page.IsBeforeLastStep)
        {
            // The last page of a slide has what belongs to the slide.
            writer.NextPageMarkups = [];
            return;
        }

        var annotations = new List<PdfPageAnnotation>();
        bool embeds = options.Attachments.EmbedOleData || options.Attachments.FileAttachmentAnnotations;
        if (embeds)
        {
            _files ??= new EmbeddedFilesWriter(writer.Files, options.Compliance.Version == PdfVersion.Pdf20 || options.Compliance.PdfA != PdfAPart.None);
            foreach (int index in GetSlides(pageIndex))
            {
                IReadOnlyList<(OleObjectFrame Frame, int File)> added = _files.Add(presentation.Slides[index], pageIndex);
                if (options.Attachments.FileAttachmentAnnotations && page.Kind == ScenePageKind.Slide)
                {
                    annotations.AddRange(added.Select(file => FileAttachmentAnnotationWriter.Create(file.Frame, file.File, pageHeight, userUnit)));
                }
            }
        }

        if (options.Navigation.CommentsAsAnnotations && page.Kind == ScenePageKind.Slide)
        {
            Slide slide = presentation.Slides[page.Index];
            foreach (Comment comment in slide.Comments)
            {
                if (comment.Parent is null)
                {
                    annotations.Add(CommentAnnotationWriter.Create(slide, comment, pageHeight, userUnit, writer.DateForm));
                }
            }
        }

        writer.NextPageMarkups = annotations;
    }

    // Handout pages are filled in order, so the slides of a page follow from the numbers of pages and slides.
    private IEnumerable<int> GetSlides(int pageIndex)
    {
        PageRef page = pages[pageIndex];
        if (page.Kind != ScenePageKind.HandoutPage)
        {
            // Long notes take several pages of one slide, which all list its files.
            return page.Kind is ScenePageKind.Slide or ScenePageKind.NotesPage ? [page.Index] : [];
        }

        int perPage = (slides.Count + _handouts - 1) / _handouts;
        int first = pages.Take(pageIndex).Count(static other => other.Kind == ScenePageKind.HandoutPage) * perPage;
        return slides.Skip(first).Take(perPage);
    }
}
