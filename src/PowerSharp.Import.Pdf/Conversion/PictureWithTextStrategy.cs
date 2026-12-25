// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>
/// Imports a page as a picture with its text over it (T31.20.01, spec 31 FR-IMP-276, RR-IMP-013): transparent text over the whole page, or visible text over the page without its text.
/// </summary>
/// <param name="picture">Makes the picture and the shapes of the links.</param>
/// <param name="text">Makes the text boxes.</param>
/// <param name="layer">What the text over the picture looks like.</param>
internal sealed class PictureWithTextStrategy(PagePictureStrategy picture, PageText text, PdfTextLayer layer)
{
    /// <summary>Adds the picture and the text of a page to a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="content">The content of the page.</param>
    /// <param name="geometry">The box of the page.</param>
    /// <param name="placement">Where the page lies on the slide.</param>
    /// <param name="visible">The part of the slide that shows the page.</param>
    /// <param name="links">The links of the page.</param>
    /// <param name="slideOfPage">Finds the slide of the page with an index; <see langword="null"/> when it was not imported.</param>
    /// <param name="crop">What the picture is cut to, for a page that is larger than its slide; <see langword="null"/> for the whole page.</param>
    /// <param name="most">The most shapes of the slide; the others are left out (PS3119).</param>
    /// <returns>The picture.</returns>
    public PictureFrame Add(
        Slide slide,
        PageContent content,
        in PageGeometry geometry,
        in PagePlacement placement,
        in PdfRectangle visible,
        IReadOnlyList<PdfLink> links,
        Func<int, Slide?>? slideOfPage = null,
        PdfRectangle? crop = null,
        int most = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(content);
        bool isVisible = layer == PdfTextLayer.Visible;
        IReadOnlyList<PlannedText> texts = isVisible ? text.PlanVisibleLayer(content.Marks, placement) : text.PlanLayer(content.Marks, placement.ToSlide, visible);
        return picture.Add(slide, content, geometry, placement.ToSlide, links, slideOfPage, crop, texts, most, isVisible ? Select(content.Marks, isText: false) : null);
    }

    /// <summary>Selects the text of a page, or everything else. A group stays a group of what is selected in it, and one without anything goes.</summary>
    /// <param name="marks">The marks in painting order.</param>
    /// <param name="isText">Whether the text is wanted.</param>
    /// <returns>The marks in painting order.</returns>
    public static IReadOnlyList<PageMark> Select(IReadOnlyList<PageMark> marks, bool isText)
    {
        ArgumentNullException.ThrowIfNull(marks);
        List<PageMark> selected = new(marks.Count);
        foreach (PageMark mark in marks)
        {
            if (mark is GroupMark group)
            {
                IReadOnlyList<PageMark> members = Select(group.Marks, isText);
                if (members.Count > 0)
                {
                    selected.Add(members.Count == group.Marks.Count ? group : group.WithMarks(members));
                }
            }
            else if (mark is TextMark == isText)
            {
                selected.Add(mark);
            }
        }

        return selected;
    }
}
