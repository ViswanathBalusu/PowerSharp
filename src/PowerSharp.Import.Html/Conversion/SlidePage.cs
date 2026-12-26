// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Html;

/// <summary>A slide that is being filled: its title, its text and the tables and pictures below the text.</summary>
internal sealed class SlidePage
{
    private const int MarginDivisor = 20;
    private const double GapPoints = 7.2;

    private readonly ITextFitService? _textFit;
    private readonly LimitGuard _guard;
    private readonly AutoShape? _title;
    private readonly bool _isTextBox;
    private readonly PageLook _look;
    private AutoShape? _body;
    private TextRoom? _room;
    private NumberStarts _starts = new();
    private double _used;
    private double? _bottom;
    private double? _measured;

    /// <summary>Initializes the page of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="textFit">Measures text, or <see langword="null"/> to estimate.</param>
    /// <param name="guard">Has the cancellation signals.</param>
    /// <param name="look">What is known of the slide: that of the other new slides of its layout, or a new one.</param>
    internal SlidePage(Slide slide, ITextFitService? textFit, LimitGuard guard, PageLook look)
    {
        Slide = slide;
        _textFit = textFit;
        _guard = guard;
        _look = look;
        _title = slide.Shapes.Shapes.OfType<AutoShape>().FirstOrDefault(static shape => shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle);
        _body = FindBody(slide);
        _isTextBox = _body is null;
        IsEmpty = (_title is null || IsVacant(_title)) && (_body is null || IsVacant(_body));
        Area = look.Area ??= GetArea();
    }

    /// <summary>Gets the slide.</summary>
    internal Slide Slide { get; }

    /// <summary>Gets the area of the content, in points.</summary>
    internal (double Left, double Top, double Width, double Height) Area { get; }

    /// <summary>Gets a value indicating whether the slide has no title, text, table or picture yet.</summary>
    internal bool IsEmpty { get; private set; }

    /// <summary>Gets a value indicating whether the slide has a title placeholder.</summary>
    internal bool HasTitle => _title is not null;

    /// <summary>Gets a value indicating whether text can still be added: not below a table or a picture.</summary>
    internal bool TakesText => _bottom is null;

    /// <summary>Gets a value indicating whether the content area has something.</summary>
    internal bool HasContent => _bottom is not null || (_body is not null && !IsVacant(_body));

    /// <summary>Gets the number of text boxes that were added.</summary>
    internal int TextBoxes { get; private set; }

    /// <summary>Gets the number of pictures that were added.</summary>
    internal int Pictures { get; private set; }

    /// <summary>Gets the number of tables that were added.</summary>
    internal int Tables { get; private set; }

    /// <summary>Finds the placeholder that takes text.</summary>
    /// <param name="page">A slide or a layout.</param>
    /// <returns>The first placeholder for text or for any content, or <see langword="null"/>.</returns>
    internal static AutoShape? FindBody(SlideBase page)
    {
        return page.Shapes.Shapes.OfType<AutoShape>().FirstOrDefault(static shape => shape.Placeholder?.Type is PlaceholderType.Body or PlaceholderType.Object);
    }

    /// <summary>Gets the text of the title.</summary>
    /// <returns>The text, empty without a title.</returns>
    internal string GetTitle()
    {
        return _title?.TextBody is { } body ? string.Join(' ', body.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.Select(static item => item is Run run ? run.Text : " ")))) : string.Empty;
    }

    /// <summary>Fills the title placeholder.</summary>
    /// <param name="paragraph">Its paragraph.</param>
    internal void SetTitle(Paragraph paragraph)
    {
        TextBody body = _title!.EnsureTextBody();
        _ = body.InsertParagraph(0, paragraph);
        for (int i = body.Paragraphs.Count - 1; i > 0; i--)
        {
            body.RemoveParagraphAt(i);
        }

        IsEmpty = false;
    }

    /// <summary>Gets what makes the paragraph of the title.</summary>
    /// <param name="conversion">The document.</param>
    /// <returns>The mapper, for a title that is bold or italic without properties of its own.</returns>
    internal StyleMapper GetTitleMapper(HtmlConversion conversion)
    {
        return _look.Title ??= MapperFor(conversion, _title!.EnsureTextBody().Paragraphs[0]);
    }

    /// <summary>Gets what makes the paragraphs of the content area. It is asked for before there are any.</summary>
    /// <param name="conversion">The document.</param>
    /// <returns>The mapper, for the look of text without formatting there.</returns>
    internal StyleMapper GetTextMapper(HtmlConversion conversion)
    {
        return _look.Text ??= MapperFor(conversion, Body().Paragraphs[^1]);
    }

    /// <summary>Adds a paragraph.</summary>
    /// <param name="block">The paragraph.</param>
    /// <param name="mapper">Makes it.</param>
    /// <param name="mustFit">Whether to take it away again when it is too much.</param>
    /// <returns><see langword="true"/> when it was added.</returns>
    internal bool TryAdd(HtmlTextBlock block, StyleMapper mapper, bool mustFit)
    {
        _measured = null;
        TextBody body = Body();
        bool isFirst = HtmlImportRun.IsVacant(body);
        Paragraph paragraph = mapper.Map(block, startAt: _starts.StartOf(block.Marker));
        _ = body.InsertParagraph(body.Paragraphs.Count, paragraph);
        if (isFirst)
        {
            body.RemoveParagraphAt(0);
        }

        if (mustFit)
        {
            double height = 0;
            bool fits;
            if (_textFit is null)
            {
                height = _room!.HeightOf(paragraph, isFirst);
                fits = _room.Holds(_used + height);
            }
            else
            {
                fits = !Overflows();
            }

            if (!fits)
            {
                if (isFirst)
                {
                    // A text body always has a paragraph.
                    _ = body.InsertParagraph(0, new Paragraph());
                    _starts = new NumberStarts();
                }

                body.RemoveParagraphAt(body.Paragraphs.Count - 1);
                return false;
            }

            _used += height;
        }

        IsEmpty = false;
        return true;
    }

    /// <summary>Tells whether a paragraph fits a slide without text, and adds nothing.</summary>
    /// <param name="block">The paragraph.</param>
    /// <param name="mapper">Makes it.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool Fits(HtmlTextBlock block, StyleMapper mapper)
    {
        if (!TryAdd(block, mapper, mustFit: true))
        {
            return false;
        }

        TextBody body = Body();
        _ = body.InsertParagraph(0, new Paragraph());
        body.RemoveParagraphAt(1);
        _starts = new NumberStarts();
        _used = 0;
        _measured = null;
        return true;
    }

    /// <summary>Gets a number of characters that is certainly more than the content area holds.</summary>
    /// <returns>The number.</returns>
    internal int MostCharacters()
    {
        TextBody body = Body();
        return _room!.MostCharacters(body.Paragraphs[^1]);
    }

    /// <summary>Finds the place for a table or a picture below what the slide has.</summary>
    /// <param name="height">The height that it needs, in points.</param>
    /// <param name="top">The top edge.</param>
    /// <returns><see langword="true"/> when it fits, and always on a slide without content.</returns>
    internal bool TryPlace(double height, out double top)
    {
        if (!HasContent)
        {
            top = Area.Top;
            return true;
        }

        top = (_bottom ?? (Area.Top + MeasureText())) + GapPoints;
        return top + height <= Area.Top + Area.Height + 0.01;
    }

    /// <summary>Notes that something was placed.</summary>
    /// <param name="bottom">Its bottom edge.</param>
    /// <param name="textBoxes">The number of text boxes.</param>
    /// <param name="pictures">The number of pictures.</param>
    /// <param name="tables">The number of tables.</param>
    internal void Occupy(double bottom, int textBoxes, int pictures, int tables)
    {
        if (_bottom is null && _body is not null)
        {
            if (IsVacant(_body))
            {
                // Its prompt would show through what stands there now.
                _ = Slide.Shapes.Shapes.Remove(_body);
                _body = null;
                _room = null;
            }
            else
            {
                // The text ends where the first shape starts.
                _body.Transform = new DeclaredTransform(
                    new Point2D(Length.FromPoints(Area.Left), Length.FromPoints(Area.Top)),
                    new Size2D(Length.FromPoints(Area.Width), Length.FromPoints(Math.Min(Area.Height, MeasureText()))),
                    null,
                    null,
                    null);
            }
        }

        _bottom = bottom;
        TextBoxes += textBoxes;
        Pictures += pictures;
        Tables += tables;
        IsEmpty = false;
    }

    /// <summary>Ends the work at the slide.</summary>
    /// <param name="overflow">What happens with text that is too much.</param>
    internal void Close(HtmlOverflow overflow)
    {
        if (overflow != HtmlOverflow.Shrink || _body is null || IsVacant(_body))
        {
            return;
        }

        TextFitMeasurement? measurement = _textFit?.Measure(_body, _guard.CancellationToken);
        _body.EnsureTextBody().Properties.Autofit = measurement is { Overflows: true }
            ? new Autofit.Normal(measurement.FontScale, measurement.LineSpacingReduction == Ratio.Zero ? null : measurement.LineSpacingReduction)
            : new Autofit.Normal();
    }

    private static StyleMapper MapperFor(HtmlConversion conversion, Paragraph paragraph)
    {
        EffectiveRunProperties effective = paragraph.GetEffective().DefaultRun;
        return new StyleMapper(conversion, effective.Bold, effective.Italic);
    }

    private static bool IsVacant(AutoShape shape)
    {
        return shape.TextBody is not { } body || HtmlImportRun.IsVacant(body);
    }

    private bool Overflows()
    {
        return _textFit is ITextOverflowProbe probe ? probe.Overflows(_body!, _guard.CancellationToken) : _textFit!.Measure(_body!, _guard.CancellationToken).Overflows;
    }

    // The height of the text with the margins of its text body.
    private double MeasureText()
    {
        if (_body is null || IsVacant(_body))
        {
            return 0;
        }

        if (_textFit is not null)
        {
            return _textFit.Measure(_body, _guard.CancellationToken).RequiredHeight.ToPoints();
        }

        if (_measured is { } known)
        {
            return known;
        }

        _ = Body();
        double height = _room!.InsetHeight;
        bool isFirst = true;
        foreach (Paragraph paragraph in _body.TextBody!.Paragraphs)
        {
            height += _room.HeightOf(paragraph, isFirst);
            isFirst = false;
        }

        _measured = height;
        return height;
    }

    private TextBody Body()
    {
        if (_body is null)
        {
            _body = Slide.Shapes.Shapes.AddTextBox(ToRect(Area));
            TextBoxes++;
        }

        TextBody body = _body.EnsureTextBody();
        if (_room is null)
        {
            _room = _look.Room ??= new TextRoom(_body, body);
            if (!HtmlImportRun.IsVacant(body))
            {
                bool isFirst = true;
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    _used += _room.HeightOf(paragraph, isFirst);
                    isFirst = false;
                }
            }
        }

        return body;
    }

    private (double Left, double Top, double Width, double Height) GetArea()
    {
        if (!_isTextBox)
        {
            Rect2D frame = _body!.GetSlideBounds(BoundsKind.Frame);
            if (frame.Width > Length.Zero && frame.Height > Length.Zero)
            {
                return (frame.X.ToPoints(), frame.Y.ToPoints(), frame.Width.ToPoints(), frame.Height.ToPoints());
            }
        }

        // Without a placeholder the content has the slide but for a margin, below the title.
        SlideSize size = Slide.Presentation!.SlideSize;
        double width = size.Width.ToPoints();
        double height = size.Height.ToPoints();
        double top = height / MarginDivisor;
        if (_title is not null)
        {
            Rect2D title = _title.GetSlideBounds(BoundsKind.Frame);
            double below = (title.Y + title.Height).ToPoints() + GapPoints;
            top = below < height / 2 ? Math.Max(top, below) : top;
        }

        return (width / MarginDivisor, top, width - (2 * width / MarginDivisor), height - top - (height / MarginDivisor));
    }

    private static Rect2D ToRect((double Left, double Top, double Width, double Height) area)
    {
        return new Rect2D(Length.FromPoints(area.Left), Length.FromPoints(area.Top), Length.FromPoints(area.Width), Length.FromPoints(area.Height));
    }
}
