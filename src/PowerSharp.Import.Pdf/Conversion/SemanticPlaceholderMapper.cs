// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>
/// Puts the title of a page, and the only other text, into the placeholders of its slide (spec 31 FR-IMP-281, T31.21.06). They keep the look and the place that they have on
/// the page.
/// </summary>
internal static class SemanticPlaceholderMapper
{
    /// <summary>Finds the texts that go into placeholders.</summary>
    /// <param name="items">The text of the page in reading order.</param>
    /// <param name="slide">The slide with the empty placeholders of its layout.</param>
    /// <param name="page">The part of the slide that shows the page, in points.</param>
    public static void Assign(IReadOnlyList<TextItem> items, Slide slide, PdfRectangle page)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(slide);
        if (FindEmpty(slide, PlaceholderType.Title, PlaceholderType.CenteredTitle) is not { } title || TitleDetector.Find(items, page) is not { } heading)
        {
            return;
        }

        heading.Placeholder = title;
        TextItem[] rest = [.. items.Where(item => !ReferenceEquals(item, heading) && TitleDetector.IsText(item))];
        if (rest.Length == 1 && FindEmpty(slide, PlaceholderType.Body, PlaceholderType.Object) is { } body)
        {
            rest[0].Placeholder = body;
        }
    }

    /// <summary>States every format that text would otherwise take from the placeholder of the layout.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="body">Its text.</param>
    public static void Detach(AutoShape shape, TextBody body)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(body);
        shape.Format.Effects = new EffectList();
        body.Properties.VerticalType ??= VerticalTextKind.Horizontal;
        body.Properties.ColumnCount = 1;
        body.Properties.AnchorCenter = false;
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            ParagraphProperties format = paragraph.Properties;
            format.Bullet ??= new Bullet.None();
            format.MarginRight ??= Length.Zero;
            format.LineSpacing ??= TextSpacing.FromPercent(Ratio.One);
            format.SpaceBefore ??= TextSpacing.FromPoints(Length.Zero);
            format.SpaceAfter ??= TextSpacing.FromPoints(Length.Zero);
            foreach (RunProperties run in paragraph.Runs.Select(static run => run.Properties))
            {
                run.Caps ??= TextCaps.None;
                run.Underline ??= TextUnderline.None;
                run.Strike ??= TextStrike.None;
                run.Baseline ??= Ratio.Zero;
                run.Spacing ??= Length.Zero;
            }
        }
    }

    private static Shape? FindEmpty(Slide slide, PlaceholderType first, PlaceholderType second)
    {
        return slide.Shapes.Shapes.FirstOrDefault(shape => shape is AutoShape { Placeholder: { } placeholder } text && (placeholder.Type == first || placeholder.Type == second)
            && string.IsNullOrEmpty(text.TextBody?.GetPlainText()));
    }
}
