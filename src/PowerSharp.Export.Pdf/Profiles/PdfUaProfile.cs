// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>
/// The rules of a profile for assistive technology: PDF/UA-1 and, where it says so, PDF/A level a (spec 27 FR-PDF-336, FR-PDF-339, FR-PDF-341,
/// FR-PDF-305; ISO 14289-1 section 7).
/// </summary>
internal static class PdfUaProfile
{
    private const string IdentificationNamespace = "http://www.aiim.org/pdfua/ns/id/";
    private const int MaxListed = 20;

    /// <summary>Declares the identification of PDF/UA-1 for the XMP packet of PDF/A-1, PDF/A-2 and PDF/A-3, which know only the schemas of their time (FR-PDF-341).</summary>
    public static XmpExtensionSchema IdentificationSchema { get; } = new(
        "PDF/UA Universal Accessibility Schema",
        IdentificationNamespace,
        "pdfuaid",
        [new XmpExtensionProperty("part", "Integer", "internal", "Indicates which part of ISO 14289 the document follows")]);

    /// <summary>
    /// Fails for pages whose structure is not made for assistive technology yet, before anything is written: comments.
    /// </summary>
    /// <param name="compliance">The compliance, which needs a structure.</param>
    /// <param name="layout">The layout of the pages.</param>
    /// <param name="reporter">Receives the error.</param>
    public static void RequireSlides(PdfCompliance compliance, PageLayoutOptions layout, DiagnosticsReporter? reporter)
    {
        if (layout is not (SlidePageLayout { Comments: CommentsPlacement.None } or NotesPageLayout { Comments: CommentsPlacement.None } or HandoutPageLayout { IncludeCommentPages: false }))
        {
            Refuse(compliance, "the structure of comments is not complete yet", reporter);
        }
    }

    /// <summary>Gives the document a title, which PDF/UA needs: its own or, when it has none, the title of its first slide (FR-PDF-341).</summary>
    /// <param name="information">The values of the document.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="compliance">The compliance.</param>
    /// <param name="reporter">Receives <c>PS2702</c> for the title of the slide, or the error when there is no title.</param>
    /// <returns>The values with a title.</returns>
    public static PdfInformation RequireTitle(PdfInformation information, Presentation presentation, PdfCompliance compliance, DiagnosticsReporter reporter)
    {
        if (!string.IsNullOrWhiteSpace(information.Title))
        {
            return information;
        }

        string? title = presentation.Slides.Select(static slide => slide.GetTitle()).FirstOrDefault(static text => !string.IsNullOrWhiteSpace(text));
        if (title is null)
        {
            Refuse(compliance, "the document has no title; set PdfMetadataOptions.Title", reporter);
        }

        title = title!.ReplaceLineEndings(" ").Replace('\v', ' ').Trim();
        PdfSecurityHandler.ReportAdjustment(reporter, "Title", MessageText.Sanitize(title));
        return information with { Title = title };
    }

    /// <summary>Fails for figures and formulas without alternate text, and for PDF/UA also for headings that skip a level.</summary>
    /// <param name="elements">Every element of the tree, in reading order.</param>
    /// <param name="slides">The number of the slide of each page.</param>
    /// <param name="checkHeadings">Whether the levels of headings are checked too, as PDF/UA asks (ISO 14289-1 section 7.4.2).</param>
    /// <param name="reporter">Receives the error.</param>
    public static void CheckTree(IEnumerable<PdfStructureElement> elements, IReadOnlyList<int> slides, bool checkHeadings, DiagnosticsReporter? reporter)
    {
        var missing = new List<string>();
        int level = 0;
        foreach (PdfStructureElement element in elements)
        {
            StructureTag tag = element.Tag;
            if (tag.Role is StructureRole.Figure or StructureRole.Formula && string.IsNullOrWhiteSpace(tag.AlternateText) && string.IsNullOrWhiteSpace(tag.ActualText))
            {
                missing.Add(element.ElementRef is { } reference ? MessageText.Sanitize(reference) : "a " + tag.Role + " on slide " + Number(slides[element.PageIndex]));
            }

            if (checkHeadings && tag.Role is >= StructureRole.H1 and <= StructureRole.H6)
            {
                int next = tag.Role - StructureRole.H1 + 1;
                if (next > level + 1)
                {
                    PdfExportException.Throw(
                        reporter,
                        DiagnosticDescriptors.HeadingLevelsSkipUnderPDFUA,
                        "Slide " + Number(slides[element.PageIndex]) + " has a heading of level " + Number(next)
                        + (level == 0 ? " as the first one of the document." : " after one of level " + Number(level) + "."));
                }

                level = next;
            }
        }

        if (missing.Count > 0)
        {
            string more = missing.Count > MaxListed ? " and " + Number(missing.Count - MaxListed) + " more" : "";
            PdfExportException.Throw(
                reporter,
                DiagnosticDescriptors.FigureOrFormulaWithoutAlternateText,
                "Give a description to, or mark as decorative: " + string.Join(", ", missing.Take(MaxListed)) + more + ".");
        }
    }

    /// <summary>
    /// Fails when the tree of a slide says less than its shapes: a title without a heading, bullets without a list, a table without a table
    /// element, or a paragraph that has no element. A file with such a tree would claim tags that say what the content is (ISO 14289-1
    /// section 7.1, ISO 19005-1 section 6.8) without having them (FR-PDF-305).
    /// </summary>
    /// <param name="elements">The elements of the page of the slide.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="compliance">The compliance.</param>
    /// <param name="reporter">Receives the error.</param>
    /// <param name="shown">The state of the animations that the page shows, or <see langword="null"/> when it shows the slide as declared.</param>
    public static void CheckSlide(IReadOnlyCollection<PdfStructureElement> elements, Slide slide, PdfCompliance compliance, DiagnosticsReporter? reporter, SlideAnimationState? shown = null)
    {
        int titles = 0;
        int bullets = 0;
        int paragraphs = 0;
        int tables = 0;
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            // Decorative shapes, footers and the like are artifacts, and what an animation took away has no element.
            if (shape.IsHidden || shape.IsDecorative || (shown is not null && ExportPageSource.HidesPart(shown, shape))
                || shape.Placeholder is { Type: PlaceholderType.Header or PlaceholderType.Footer or PlaceholderType.DateTime or PlaceholderType.SlideNumber })
            {
                continue;
            }

            tables += shape is Table ? 1 : 0;
            if (shape is not AutoShape { TextBody: { } body })
            {
                continue;
            }

            int before = paragraphs;
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                if (!string.IsNullOrWhiteSpace(paragraph.Text))
                {
                    paragraphs++;
                    bullets += paragraph.GetEffective().Bullet.IsVisible ? 1 : 0;
                }
            }

            titles += paragraphs > before && shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle ? 1 : 0;
        }

        string? gap = null;
        if (titles > 0 && !elements.Any(static element => element.Role is >= StructureRole.H1 and <= StructureRole.H6))
        {
            gap = "its title is not a heading";
        }
        else if (bullets > 0 && !elements.Any(static element => element.Role == StructureRole.L))
        {
            gap = "its bullets are not a list";
        }
        else if (tables > elements.Count(static element => element.Role == StructureRole.Table))
        {
            gap = "a table is not a table";
        }
        else if (paragraphs > elements.Count(static element => element.Role is StructureRole.P or StructureRole.LBody or (>= StructureRole.H1 and <= StructureRole.H6)))
        {
            gap = "several paragraphs share one element";
        }

        if (gap is not null)
        {
            Refuse(compliance, "in the structure of slide " + Number(slide.Number) + " " + gap + ", which this version cannot tag yet", reporter);
        }
    }

    private static string Number(int number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }

    private static void Refuse(PdfCompliance compliance, string why, DiagnosticsReporter? reporter)
    {
        PdfExportException.Throw(
            reporter, DiagnosticDescriptors.OptionConflictsWithResolvedProfile, "Compliance = " + compliance + " cannot be claimed: " + why + ".");
    }
}
