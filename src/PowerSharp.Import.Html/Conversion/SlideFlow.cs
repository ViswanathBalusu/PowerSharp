// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Import.Html;

/// <summary>Distributes the blocks of a document over slides (spec 31 section 6.10, FR-IMP-382 to FR-IMP-386).</summary>
/// <remarks>
/// A slide has its text in one placeholder, and tables and pictures below it. Text after a table or a picture therefore goes to a continuation slide, whatever <see cref="HtmlOverflow"/> says, so that
/// the order of the document is kept.
/// </remarks>
internal sealed class SlideFlow
{
    private const string Continuation = " (cont.)";
    private const double DefaultTextBoxInset = 3.6;
    private const double GapPoints = 3.6;

    private readonly Presentation _presentation;
    private readonly HtmlSlideImportOptions _options;
    private readonly HtmlImportRun _run;
    private readonly SlideLayout _layout;
    private readonly List<SlidePage> _pages = [];
    private HtmlConversion? _conversion;
    private HtmlConversion? _shapes;
    private StyleMapper? _mapper;
    private SlidePage? _page;
    private int _next;

    // The title that continuation slides repeat: the heading, or the text of a title that the start slide had.
    private HtmlTextBlock? _heading;
    private string _title = string.Empty;

    /// <summary>Initializes the flow of one import.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="run">The import.</param>
    internal SlideFlow(Presentation presentation, HtmlSlideImportOptions options, HtmlImportRun run)
    {
        _presentation = presentation;
        _options = options;
        _run = run;
        _layout = options.Layout ?? FindLayout(presentation);
        _next = options.StartSlide is { } start ? presentation.Slides.IndexOf(start) + 1 : options.InsertAt ?? presentation.Slides.Count;
    }

    /// <summary>Imports a document.</summary>
    /// <param name="fragment">The document.</param>
    /// <returns>The slides and the report.</returns>
    internal HtmlSlidesImportResult Import(ClipboardFragment fragment)
    {
        HtmlImportOptions content = _options.Content;
        double baseSize = (content.BaseFontSize ?? GetBaseSize()).ToPoints();
        _conversion = new HtmlConversion(fragment, content, baseSize, _run.Guard, _run.Diagnostics) { TablesAsShapes = _options.TablesAsShapes };
        using ResourceLoader? resources = content.Images == HtmlImagePolicy.Pictures
            ? new ResourceLoader(_presentation, content.Resources, _conversion.Links.BaseUri, content.Limits, _run.Guard, _run.Diagnostics)
            : null;
        _conversion.Resources = resources;
        List<HtmlBlock> blocks = BlockBuilder.Build(_conversion, FlowTarget.Slides);
        using ProgressScope progress = _run.BeginProgress(blocks.Count);
        foreach (HtmlBlock block in blocks)
        {
            _run.Guard.Tick();
            progress.Advance();
            switch (block)
            {
                case HtmlTextBlock text when text.HeadingLevel > 0 && text.HeadingLevel <= _options.SplitAtHeadingLevel:
                    AddHeading(text);
                    break;
                case HtmlTextBlock text:
                    AddText(text);
                    break;
                case HtmlTableBlock table:
                    AddTable(table);
                    break;
                case HtmlPictureBlock picture:
                    AddPicture(picture);
                    break;
                default:
                    break;
            }
        }

        _page?.Close(_options.Overflow);
        return new HtmlSlidesImportResult([.. _pages.Select(static page => page.Slide)], _run.Report([.. _pages.Select(ReportOf)]));
    }

    private static SlideLayout FindLayout(Presentation presentation)
    {
        SlideLayout? withBody = null;
        SlideLayout? blank = null;
        foreach (SlideLayout layout in presentation.Layouts)
        {
            if (SlidePage.FindBody(layout) is not null)
            {
                if (layout.Shapes.Shapes.Any(static shape => shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle))
                {
                    return layout;
                }

                withBody ??= layout;
            }
            else if (layout.LayoutType == SlideLayoutType.Blank)
            {
                blank ??= layout;
            }
        }

        return withBody ?? blank ?? (presentation.Layouts.Count > 0 ? presentation.Layouts[0] : throw new InvalidOperationException("The presentation has no layout for new slides."));
    }

    private Length GetBaseSize()
    {
        AutoShape? body = (_options.StartSlide is { } start ? SlidePage.FindBody(start) : null) ?? SlidePage.FindBody(_layout);
        return body?.TextBody is { Paragraphs.Count: > 0 } text ? text.Paragraphs[0].GetEffective().DefaultRun.Size : Length.FromPoints(HtmlTableBuilder.TextSizePoints);
    }

    private ImportedUnitReport ReportOf(SlidePage page)
    {
        string unit = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"slide:{_presentation.Slides.IndexOf(page.Slide) + 1}");
        return new ImportedUnitReport(unit, ElementRef.Of(page.Slide), null, null, 0, page.TextBoxes, page.Pictures, page.Tables, 0, null);
    }

    // The slide that takes the next content.
    private SlidePage Page()
    {
        if (_page is not null)
        {
            return _page;
        }

        if (_options.StartSlide is { } start)
        {
            Open(new SlidePage(start, _options.TextFit, _run.Guard));
            _title = _page!.GetTitle();
            return _page;
        }

        return AddSlide(_layout);
    }

    private SlidePage AddSlide(SlideLayout layout)
    {
        _page?.Close(_options.Overflow);
        _ = _run.Guard.Charge(_run.Limits[HtmlLimitKind.MaxSlides], 1);
        Slide slide = _presentation.Slides.Insert(_next++, layout);
        return Open(new SlidePage(slide, _options.TextFit, _run.Guard));
    }

    private SlidePage Open(SlidePage page)
    {
        _page = page;
        _pages.Add(page);
        _mapper = null;
        return page;
    }

    private void AddHeading(HtmlTextBlock heading)
    {
        SlidePage page = Page();
        if (!page.IsEmpty)
        {
            page = AddSlide(_layout);
        }

        _heading = heading;
        _title = string.Empty;
        if (page.HasTitle)
        {
            SetTitle(page, heading);
            return;
        }

        // Without a title placeholder the heading is the first paragraph.
        AddText(heading);
    }

    private SlidePage Continue()
    {
        SlideLayout? own = _page!.Slide.Layout;
        SlidePage page = AddSlide(own is not null && (SlidePage.FindBody(own) is not null || ReferenceEquals(own, _options.Layout)) ? own : _layout);
        if (!page.HasTitle)
        {
            return page;
        }

        if (_heading is { } heading)
        {
            HtmlInline last = heading.Items.LastOrDefault(static item => item.Text is not null, new HtmlInline(heading.Format, string.Empty));
            SetTitle(page, heading.With([.. heading.Items, last with { Text = Continuation }], isStart: true, isEnd: true));
        }
        else if (_title.Length > 0)
        {
            string title = _title.EndsWith(Continuation, StringComparison.Ordinal) ? _title : _title + Continuation;
            page.SetTitle(_ =>
            {
                var paragraph = new Paragraph();
                paragraph.AppendRun(title);
                return paragraph;
            });
        }

        return page;
    }

    private void SetTitle(SlidePage page, HtmlTextBlock heading)
    {
        page.SetTitle(effective => new StyleMapper(_conversion!, effective.Bold, effective.Italic).Map(heading, isTitle: true));
    }

    private StyleMapper Mapper(SlidePage page)
    {
        if (_mapper is null)
        {
            EffectiveRunProperties effective = page.GetTextProperties();
            _mapper = new StyleMapper(_conversion!, effective.Bold, effective.Italic);
        }

        return _mapper;
    }

    private void AddText(HtmlTextBlock block)
    {
        SlidePage page = Page();
        if (!page.TakesText)
        {
            page = Continue();
        }

        if (_options.Overflow != HtmlOverflow.Split)
        {
            _ = page.TryAdd(block, Mapper(page), mustFit: false);
            return;
        }

        var cutter = new BlockCutter(block);
        int start = 0;
        while (true)
        {
            // Text that certainly does not fit is not even tried, so that a long paragraph is not copied for each slide that it takes.
            int most = page.MostCharacters();
            HtmlTextBlock rest = start == 0 ? block : cutter.Slice(start, cutter.Length);
            if (cutter.Length - start <= most && page.TryAdd(rest, Mapper(page), mustFit: true))
            {
                return;
            }

            if (page.HasContent)
            {
                page = Continue();
                continue;
            }

            int end = FindEnd(page, cutter, start, most);
            _ = page.TryAdd(end == cutter.Length ? rest : cutter.Slice(start, end), Mapper(page), mustFit: false);
            start = cutter.SkipSpace(end);
            if (start >= cutter.Length)
            {
                return;
            }

            page = Continue();
        }
    }

    // Finds the longest part that fits an empty slide: up to the end of a sentence, else up to that of a word, else one word whether it fits or not.
    private int FindEnd(SlidePage page, BlockCutter cutter, int start, int most)
    {
        (List<int> sentences, List<int> words) = cutter.FindEnds(start, most);
        foreach (List<int> ends in (ReadOnlySpan<List<int>>)[sentences, words])
        {
            int low = 0;
            int high = ends.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (Fits(page, cutter.Slice(start, ends[middle])))
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            if (low > 0)
            {
                return ends[low - 1];
            }
        }

        // One word without an end in sight: a part of it, so that a hostile text does not make one endless paragraph for each slide.
        return words.Count > 0 ? words[0] : Math.Min(cutter.Length, start + most);
    }

    private bool Fits(SlidePage page, HtmlTextBlock part)
    {
        return page.Fits(part, Mapper(page));
    }

    private HtmlConversion Shapes()
    {
        return _shapes ??= _conversion!.WithBaseSize(_options.Content.BaseFontSize?.ToPoints() ?? HtmlTableBuilder.TextSizePoints);
    }

    private double TextSize()
    {
        return _options.Content.BaseFontSize?.ToPoints() ?? HtmlTableBuilder.TextSizePoints;
    }

    private void AddTable(HtmlTableBlock block)
    {
        SlidePage page = Page();
        var table = new HtmlTableBuilder(Shapes(), block, page.Area.Width);
        double caption = HeightOfTextBox(table.Caption, page.Area.Width);
        double top = Place(ref page, caption + table.Height);
        if (caption > 0)
        {
            AddTextBox(page, table.Caption, page.Area.Left, top, page.Area.Width, caption - GapPoints);
        }

        Table shape = table.AddTo(page.Slide.Shapes.Shapes, page.Area.Left, top + caption);
        page.Occupy(top + caption + shape.Rows.Sum(static row => row.Height.ToPoints()), caption > 0 ? 1 : 0, 0, 1);
    }

    private void AddPicture(HtmlPictureBlock block)
    {
        SlidePage page = Page();
        double caption = HeightOfTextBox(block.Caption, page.Area.Width);
        (double width, double height) = SizeOf(block, page.Area.Width, Math.Max(1, page.Area.Height - caption));
        double top = Place(ref page, height + caption);

        // A continuation slide of another layout can have another area.
        (width, height) = SizeOf(block, page.Area.Width, Math.Max(1, page.Area.Height - caption));
        var bounds = new Rect2D(Length.FromPoints(page.Area.Left), Length.FromPoints(top), Length.FromPoints(width), Length.FromPoints(height));
        PictureFrame picture = page.Slide.Shapes.Shapes.AddPicture(block.Image.Image.Reference, bounds, PictureFit.Stretch);
        if (block.AltText is { } alternative)
        {
            if (string.IsNullOrWhiteSpace(alternative))
            {
                picture.IsDecorative = true;
            }
            else
            {
                picture.AltText = alternative;
            }
        }

        if (block.Link is { } link)
        {
            picture.ClickAction = link;
        }

        if (caption > 0)
        {
            AddTextBox(page, block.Caption, page.Area.Left, top + height + GapPoints, page.Area.Width, caption - GapPoints);
        }

        page.Occupy(top + height + caption, caption > 0 ? 1 : 0, 1, 0);
    }

    private double Place(ref SlidePage page, double height)
    {
        if (!page.TryPlace(height, out double top))
        {
            page = Continue();
            _ = page.TryPlace(height, out top);
        }

        return top;
    }

    // The size of the document, else the intrinsic one; with only one side given the other keeps the proportions. Larger than the content area it is scaled to fit.
    private static (double Width, double Height) SizeOf(HtmlPictureBlock block, double availableWidth, double availableHeight)
    {
        double ratio = block.Image.HeightPoints / Math.Max(block.Image.WidthPoints, 1e-6);
        double? width = Resolve(block.Width, availableWidth);
        double? height = Resolve(block.Height, availableHeight);
        double w = width ?? (height is { } h ? h / Math.Max(ratio, 1e-6) : block.Image.WidthPoints);
        double own = height ?? w * ratio;
        double scale = Math.Min(1, Math.Min(availableWidth / Math.Max(w, 1e-6), availableHeight / Math.Max(own, 1e-6)));
        return (Math.Max(1, w * scale), Math.Max(1, own * scale));

        static double? Resolve(CssSize size, double whole)
        {
            return size.Kind switch
            {
                CssSizeKind.Points when size.Value > 0 => size.Value,
                CssSizeKind.Percentage when size.Value > 0 => size.Value * whole,
                _ => null,
            };
        }
    }

    // With the gap to what it belongs to; 0 for none.
    private double HeightOfTextBox(IReadOnlyList<HtmlTextBlock> blocks, double width)
    {
        return blocks.Count == 0 ? 0 : TextRoom.Estimate(blocks, width - (4 * DefaultTextBoxInset), TextSize()) + (2 * DefaultTextBoxInset) + GapPoints;
    }

    private void AddTextBox(SlidePage page, IReadOnlyList<HtmlTextBlock> blocks, double left, double top, double width, double height)
    {
        AutoShape box = page.Slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(left), Length.FromPoints(top), Length.FromPoints(width), Length.FromPoints(height)));
        HtmlTableBuilder.WriteText(box.EnsureTextBody(), blocks, new StyleMapper(Shapes()));
    }
}
