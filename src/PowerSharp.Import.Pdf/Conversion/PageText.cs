// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>The text of an editable page.</summary>
/// <param name="Texts">The text boxes and tables.</param>
/// <param name="Links">The links that are not on text and become shapes.</param>
/// <param name="Unclear">Where the structure is not clear.</param>
internal sealed record PageTextPlan(PlannedTexts Texts, IReadOnlyList<PdfLink> Links, UnclearStructure Unclear);

/// <summary>Connects the text of pages with their shapes, pictures and links (T31.19.04, spec 31 sections 6.4 and 6.5).</summary>
/// <param name="options">The options.</param>
/// <param name="language">The language of the document, or <see langword="null"/>.</param>
/// <param name="structure">The structure of the document, or <see langword="null"/>.</param>
/// <param name="fonts">Finds the fonts of editable text.</param>
/// <param name="links">Makes the hyperlinks.</param>
/// <param name="guard">Receives diagnostics and cancels.</param>
internal sealed class PageText(PdfImportOptions options, string? language, StructureTree? structure, PdfFontFactory fonts, LinkShapes links, LimitGuard guard)
{
    /// <summary>Plans the text of an editable page.</summary>
    /// <param name="marks">The marks in painting order, without groups and without text outside of its clip.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="pageLinks">The links of the page.</param>
    /// <param name="slide">The slide, whose placeholders are used when the options say so.</param>
    /// <param name="visible">The part of the slide that shows the page.</param>
    /// <returns>The plan.</returns>
    public PageTextPlan Plan(IReadOnlyList<PageMark> marks, PdfMatrix toSlide, IReadOnlyList<PdfLink> pageLinks, Slide slide, PdfRectangle visible)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(pageLinks);
        IReadOnlyList<PlacedLink> placed = LinkPlacement.Place(pageLinks, marks.OfType<TextMark>());
        TextPlan plan = new TextConverter(
            new TextConversionOptions
            {
                Grouping = options.TextGrouping,
                DetectBullets = options.DetectBullets,
                DetectTables = options.DetectTables,
                DetectUnruledTables = options.DetectUnruledTables,
                Structure = structure,
                InvisibleText = options.InvisibleText,
                TextMode = options.TextMode,
                Limits = options.Limits,
                Language = language,
                FindFont = fonts.FindEditable,
                CreateLink = links.ToHyperlink,
                CreateFill = (PdfPaint paint, in PdfRectangle bounds, double alpha) => CreateFill(paint, bounds, alpha, toSlide),
            },
            guard).Plan(marks, toSlide, placed);
        if (options.SemanticPlaceholders)
        {
            SemanticPlaceholderMapper.Assign(plan.Items, slide, visible);
        }

        return new PageTextPlan(
            new PlannedTexts([.. plan.Items.Select(static item => new PlannedText(item.Order, item.AddTo) { Form = item.Form })], plan.Consumed),
            [.. placed.Where(static link => link.IsShape).Select(static link => link.Link)],
            plan.Unclear);
    }

    /// <summary>Reports where the structure of a page is not clear (PS3123). The counts say how much there is to check.</summary>
    /// <param name="unclear">The counts.</param>
    public void Report(UnclearStructure unclear)
    {
        if (unclear != default)
        {
            guard.Aggregator?.Report(
                DiagnosticDescriptors.PdfStructureUnclear,
                [new("grids", unclear.Grids.ToString(CultureInfo.InvariantCulture)), new("lines", unclear.Lines.ToString(CultureInfo.InvariantCulture))]);
        }
    }

    /// <summary>Plans the transparent text over the picture of a page (FR-IMP-276). Links are not on it: a hyperlink would give the text the color of the theme.</summary>
    /// <param name="marks">The marks of the page.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="visible">The part of the slide that shows the page.</param>
    /// <returns>The text boxes in reading order.</returns>
    public IReadOnlyList<PlannedText> PlanLayer(IReadOnlyList<PageMark> marks, PdfMatrix toSlide, PdfRectangle visible)
    {
        ArgumentNullException.ThrowIfNull(marks);
        List<PageMark> texts = [];
        AddTexts(marks, toSlide, visible, texts);
        TextPlan plan = new TextConverter(
            new TextConversionOptions
            {
                Grouping = options.TextGrouping,
                DetectBullets = false,
                InvisibleText = InvisibleTextPolicy.KeepTransparent,
                Limits = options.Limits,
                Language = language,
                Structure = structure,
                FindFont = fonts.FindEditable,
            },
            guard).Plan(texts, toSlide);
        return [.. plan.Items.OrderBy(static item => item.Order).Select(static item => new PlannedText(item.Order, item.AddTo))];
    }

    /// <summary>Plans the visible text over the picture of a page without its text (FR-IMP-276). Underlines and other lines at the text stay in the picture.</summary>
    /// <param name="marks">The marks of the page.</param>
    /// <param name="placement">Where the page lies on the slide.</param>
    /// <returns>The text boxes in reading order.</returns>
    public IReadOnlyList<PlannedText> PlanVisibleLayer(IReadOnlyList<PageMark> marks, in PagePlacement placement)
    {
        ArgumentNullException.ThrowIfNull(marks);
        PdfMatrix toSlide = placement.ToSlide;
        var clips = new ClipApproximator(
            new PathOperations(guard, options.Limits), toSlide, toSlide.TransformBounds(placement.Page), new PdfRectangle(0, 0, placement.Slide.Width, placement.Slide.Height), guard);
        List<PageMark> texts = [];

        // The text is not in the picture, so it cannot get the effect of a group there.
        foreach (FlatMark mark in new GroupConverter(hasRasterizer: false, guard).Flatten(PictureWithTextStrategy.Select(marks, isText: true)))
        {
            PageMark? visible = mark.Mark is TextMark { IsInvisible: false } text ? clips.Cut(text) : mark.Mark;
            if (visible is not null)
            {
                texts.Add(visible);
            }
        }

        TextPlan plan = new TextConverter(
            new TextConversionOptions
            {
                Grouping = options.TextGrouping,
                DetectBullets = options.DetectBullets,
                InvisibleText = options.InvisibleText,
                Limits = options.Limits,
                Language = language,
                Structure = structure,
                FindFont = fonts.FindEditable,
                CreateFill = (PdfPaint paint, in PdfRectangle bounds, double alpha) => CreateFill(paint, bounds, alpha, toSlide),
            },
            guard).Plan(texts, toSlide);
        return [.. plan.Items.OrderBy(static item => item.Order).Select(static item => new PlannedText(item.Order, item.AddTo))];
    }

    // The gradient along an axis is made by the text itself, which knows its direction; a gradient around a center is the same in every direction.
    private Fill? CreateFill(PdfPaint paint, in PdfRectangle bounds, double alpha, in PdfMatrix toSlide)
    {
        if (paint.Pattern is not { } pattern || pattern.Shading is AxialShading)
        {
            return null;
        }

        if (pattern.Shading is RadialShading radial && GradientConverter.Convert(radial, pattern.Matrix * toSlide, radial.Background, alpha, bounds) is { } gradient)
        {
            return gradient;
        }

        guard.Aggregator?.Report(DiagnosticDescriptors.PdfPaintApproximated);
        return PatternFillConverter.GetAverage(EditablePaint.From(paint, alpha)) is { } average ? new SolidFill(average) : null;
    }

    private static bool IsInside(PdfPoint point, in PdfRectangle area)
    {
        return point.X >= area.X0 && point.X <= area.X1 && point.Y >= area.Y0 && point.Y <= area.Y1;
    }

    // The picture shows how the text is cut, so only glyphs outside of the slide are left out here.
    private void AddTexts(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, in PdfRectangle visible, List<PageMark> texts)
    {
        foreach (PageMark mark in marks)
        {
            guard.Tick();
            if (mark is GroupMark group)
            {
                AddTexts(group.Marks, toSlide, visible, texts);
            }
            else if (mark is TextMark text && (!text.IsInvisible || options.InvisibleText != InvisibleTextPolicy.Drop))
            {
                PdfMatrix matrix = toSlide;
                PdfRectangle area = visible;
                TextGlyph[] glyphs = [.. text.Glyphs.Where(glyph => IsInside(matrix.Transform(glyph.Origin), area))];
                if (glyphs.Length != 0)
                {
                    texts.Add(text.ToInvisible([.. glyphs]));
                }
            }
        }
    }
}
