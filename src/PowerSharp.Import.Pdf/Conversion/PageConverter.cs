// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Graphics.Backends;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>Converts the pages of a document into slides, one after the other (spec 31 section 6).</summary>
internal sealed class PageConverter : IDisposable
{
    private const double EmuPerPoint = 12_700;

    private readonly PdfDocument _document;
    private readonly PdfImportOptions _options;
    private readonly LimitGuard _guard;
    private readonly ContentInterpreter _interpreter;
    private readonly PdfFontFactory _fonts;
    private readonly Actions _actions;
    private readonly ImageStore _images;
    private readonly ImageCollection _pictures;
    private readonly IRasterIslandRenderer? _rasterizer;
    private readonly RasterApproximation _raster;
    private readonly SizeF _slide;
    private readonly Presentation _target;
    private readonly StructureTree? _structure;
    private readonly LinkShapes _links;
    private readonly PageText _text;
    private readonly Func<int, Slide?> _slideOfPage;

    /// <summary>Initializes a converter. The slides have their final size.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="document">The document.</param>
    /// <param name="options">The options.</param>
    /// <param name="provider">The fonts that stand for fonts that are not embedded.</param>
    /// <param name="slideOfPage">Finds the slide of the page with an index; <see langword="null"/> when it is not imported.</param>
    public PageConverter(Presentation target, PdfDocument document, PdfImportOptions options, IFontProvider provider, Func<int, Slide?> slideOfPage)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        _target = target;
        _document = document;
        _options = options;
        _guard = document.Store.Guard;
        _slideOfPage = slideOfPage;
        _fonts = new PdfFontFactory(document.Store, document.Streams, provider);
        _interpreter = new ContentInterpreter(document, _fonts);
        _actions = new Actions(document.Store);
        _images = new ImageStore(document, _interpreter.Spaces, target.Blobs);
        _pictures = target.Images;
        _rasterizer = options.Rasterizer?.Invoke(target.Blobs);
        _raster = new RasterApproximation(_rasterizer, _images, _guard, options.Picture);
        _slide = new SizeF((float)(target.SlideSize.Width.Emu / EmuPerPoint), (float)(target.SlideSize.Height.Emu / EmuPerPoint));
        _structure = options.UseStructureTree ? document.Structure : null;
        _links = new LinkShapes(_guard, slideOfPage);
        _text = new PageText(options, document.Language, _structure, _fonts, _links, _guard);
    }

    /// <summary>Gets the fonts that were replaced.</summary>
    public IReadOnlyList<FontSubstitution> Substitutions => _fonts.Substitutions;

    /// <summary>Converts a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="slide">Its slide.</param>
    /// <returns>The mode that was used.</returns>
    public ChosenMode Convert(PdfPage page, Slide slide)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(slide);
        var geometry = PageGeometry.Read(page, _document.Store, _options.PageBox);
        PageContent content = _interpreter.Interpret(page, _options.Annotations, _options.NotesToComments);
        _actions.IgnoreTriggers(page.Dictionary);
        IReadOnlyList<PdfLink> links = _options.Annotations == PdfAnnotationPolicy.None
            ? []
            : new LinkAnnotations(_document, _actions).Read(page, index => _slideOfPage(index) is not null);
        PageBackground background = _options.DetectBackground ? BackgroundDetector.Detect(content.Marks, geometry.Box) : BackgroundDetector.White;
        background.ApplyTo(slide);
        PdfMatrix toSlide = PageToSlideTransform.Create(geometry, _slide.Width, _slide.Height, _options.Fit);
        PdfRectangle visible = toSlide.TransformBounds(geometry.Box).Intersect(new PdfRectangle(0, 0, _slide.Width, _slide.Height));
        if (_options.NotesToComments)
        {
            NoteAnnotations.Add(_target, slide, NoteAnnotations.Read(page, _document.Store), toSlide);
        }

        if (_options.Mode != PdfImportMode.Editable)
        {
            AddPicture(slide, content, geometry, toSlide, links, _options.Mode);
            return new ChosenMode(_options.Mode);
        }

        IReadOnlyList<PageMark> marks = background.Mark is { } paper ? [.. content.Marks.Where(mark => !ReferenceEquals(mark, paper))] : content.Marks;
        var placement = new PagePlacement(toSlide, geometry.Box, _slide) { CropsPictures = _options.Fit == PageFit.Cover };
        PageTextPlan? text = null;
        var strategy = new EditableStrategy(_images, _pictures, _raster, _options.Limits, _guard)
        {
            MergePaths = _options.MergePaths,
            GroupForms = _options.GroupFormXObjects,
            Accessibility = new AccessibilityMapper(_structure),
            Text = (texts, matrix) => (text = _text.Plan(texts, matrix, links, slide, visible)).Texts,
        };
        EditablePlan plan = strategy.Plan(marks, placement);
        ChosenMode mode = ModeFallbacks.Choose(plan.Count, _options.MaxShapesPerSlide, _raster.IsAvailable, _guard);
        if (mode.Mode != PdfImportMode.Editable)
        {
            AddPicture(slide, content, geometry, toSlide, links, mode.Mode);
            return mode;
        }

        _text.Report(text!.Unclear);
        ShapeCollection shapes = slide.Shapes.Shapes;
        EditableCounts counts = plan.AddTo(shapes, _options.MaxShapesPerSlide);
        plan.Forms?.Group(slide.Shapes);
        _ = _links.AddTo(shapes, text.Links, toSlide, visible, _options.MaxShapesPerSlide - counts.Shapes);
        return mode;
    }

    /// <summary>Disposes the rasterizer.</summary>
    public void Dispose()
    {
        (_rasterizer as IDisposable)?.Dispose();
    }

    private void AddPicture(Slide slide, PageContent content, in PageGeometry geometry, in PdfMatrix toSlide, IReadOnlyList<PdfLink> links, PdfImportMode mode)
    {
        PdfRectangle? crop = _options.Fit == PageFit.Cover ? new PdfRectangle(0, 0, _slide.Width, _slide.Height) : null;
        var renderer = new PageRenderer(_rasterizer!, _images, _guard, _options.Picture);
        PdfRectangle visible = toSlide.TransformBounds(geometry.Box).Intersect(new PdfRectangle(0, 0, _slide.Width, _slide.Height));
        IReadOnlyList<PlannedText> texts = mode == PdfImportMode.PictureWithText ? _text.PlanLayer(content.Marks, toSlide, visible) : [];
        _ = new PagePictureStrategy(renderer, _pictures, _guard).Add(slide, content, geometry, toSlide, links, _slideOfPage, crop, texts, _options.MaxShapesPerSlide);
    }
}
