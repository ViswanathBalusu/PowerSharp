// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion.Picture;

/// <summary>Imports a page as one picture with transparent shapes for its links (spec 31 FR-IMP-275).</summary>
/// <param name="renderer">Draws the page.</param>
/// <param name="images">The images of the presentation.</param>
/// <param name="guard">Receives PS3115.</param>
internal sealed class PagePictureStrategy(PageRenderer renderer, ImageCollection images, LimitGuard guard)
{
    /// <summary>The number of characters of the page text in the alternative text.</summary>
    public const int AltTextLength = 250;

    private const double PointsPerEm = 0.15;

    /// <summary>Adds the picture of a page to a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="content">The content of the page.</param>
    /// <param name="geometry">The box of the page.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="links">The links of the page.</param>
    /// <param name="slideOfPage">Finds the slide of the page with an index; <see langword="null"/> when it was not imported.</param>
    /// <param name="crop">What the picture is cut to, for a page that is larger than its slide; <see langword="null"/> for the whole page.</param>
    /// <returns>The picture.</returns>
    public PictureFrame Add(
        Slide slide, PageContent content, in PageGeometry geometry, in PdfMatrix toSlide, IReadOnlyList<PdfLink> links, Func<int, Slide?>? slideOfPage = null, PdfRectangle? crop = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(links);
        PdfRectangle bounds = toSlide.TransformBounds(geometry.Box);
        bounds = crop is { } frameOfSlide ? bounds.Intersect(frameOfSlide) : bounds;
        PagePicture picture = renderer.Render(content.Marks, toSlide, bounds);
        PresentationImage image = images.Add(picture.Data);
        PictureFrame frame = slide.Shapes.Shapes.AddPicture(image.Reference, ToRect(bounds), PictureFit.Stretch);
        frame.AltText = CreateAltText(content, (content.Page?.Index ?? 0) + 1);
        _ = new LinkShapes(guard, slideOfPage).AddTo(slide.Shapes.Shapes, links, toSlide, bounds);
        return frame;
    }

    /// <summary>Makes the alternative text: the beginning of the page text, or the number of a page without text.</summary>
    /// <param name="content">The content of the page.</param>
    /// <param name="number">The number of the page from 1.</param>
    /// <returns>The text, at most <see cref="AltTextLength"/> characters.</returns>
    public static string CreateAltText(PageContent content, int number)
    {
        ArgumentNullException.ThrowIfNull(content);
        var text = new StringBuilder();
        TextMark? last = null;
        Append(content.Marks, text, ref last);
        int length = Math.Min(text.Length, AltTextLength);

        // A pair of surrogates stays together.
        length = length < text.Length && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
        string result = text.ToString(0, length).TrimEnd();
        return result.Length > 0 ? result : string.Create(CultureInfo.InvariantCulture, $"Page {number}");
    }

    private static void Append(IReadOnlyList<PageMark> marks, StringBuilder text, ref TextMark? last)
    {
        foreach (PageMark mark in marks)
        {
            if (text.Length > AltTextLength)
            {
                return;
            }

            if (mark is GroupMark group)
            {
                Append(group.Marks, text, ref last);
            }
            else if (mark is TextMark { IsArtifact: false } run)
            {
                bool isApart = last is null || !Continues(last, run);
                foreach (TextGlyph glyph in run.Glyphs)
                {
                    AppendWords(glyph.Text, text, ref isApart);
                }

                last = run;
            }
        }
    }

    // White space of any kind becomes one space, and there is none at the start.
    private static void AppendWords(string value, StringBuilder text, ref bool isApart)
    {
        foreach (char c in value)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                isApart = true;
                continue;
            }

            if (isApart && text.Length > 0)
            {
                _ = text.Append(' ');
            }

            isApart = false;
            _ = text.Append(c);
        }
    }

    private static bool Continues(TextMark last, TextMark next)
    {
        TextGlyph end = last.Glyphs[^1];
        PdfPoint start = next.Glyphs[0].Origin;
        double limit = PointsPerEm * Math.Max(last.Size, next.Size);
        return double.Hypot(end.Origin.X + end.Advance.X - start.X, end.Origin.Y + end.Advance.Y - start.Y) <= limit;
    }

    private static Rect2D ToRect(in PdfRectangle bounds)
    {
        Length x = PageToSlideTransform.ToEmu(bounds.X0);
        Length y = PageToSlideTransform.ToEmu(bounds.Y0);
        return new Rect2D(x, y, PageToSlideTransform.ToEmu(bounds.X1) - x, PageToSlideTransform.ToEmu(bounds.Y1) - y);
    }
}
