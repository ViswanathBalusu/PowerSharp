// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>Something that text of a page becomes.</summary>
/// <param name="order">The index of its first mark in the content.</param>
/// <param name="text">Its text.</param>
/// <param name="glyphs">The glyphs that it shows.</param>
internal abstract class TextItem(int order, string text, IEnumerable<GlyphBox> glyphs)
{
    /// <summary>Gets the innermost form around all glyphs, or <see langword="null"/>.</summary>
    public FormInvocation? Form { get; } = FindForm(glyphs);

    /// <summary>Gets the block of a text box, or <see langword="null"/> for anything else.</summary>
    public virtual TextBlock? Block => null;

    /// <summary>Gets or sets the empty placeholder on the slide that a text box takes the place of, or <see langword="null"/>.</summary>
    public Shape? Placeholder { get; set; }

    /// <summary>Gets the index of the first mark in the content, which gives the place among the other shapes.</summary>
    public int Order { get; set; } = order;

    /// <summary>Gets the text.</summary>
    public string Text { get; } = text;

    /// <summary>Gets the box around the shape in slide points.</summary>
    public abstract PdfRectangle Bounds { get; }

    /// <summary>Adds the shape.</summary>
    /// <param name="shapes">The shapes of the slide.</param>
    /// <returns>The shape.</returns>
    public abstract Shape AddTo(ShapeCollection shapes);

    private static FormInvocation? FindForm(IEnumerable<GlyphBox> glyphs)
    {
        TextMark? last = null;
        FormInvocation? form = null;
        foreach (GlyphBox glyph in glyphs)
        {
            if (!ReferenceEquals(glyph.Mark, last))
            {
                form = last is null ? glyph.Mark.Form : FormGrouping.FindCommon(form, glyph.Mark.Form);
                last = glyph.Mark;
            }
        }

        return form;
    }

    /// <summary>Gives a shape its name (SR-IMP-019).</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="kind">The kind.</param>
    protected static void SetName(Shape shape, string kind)
    {
        ArgumentNullException.ThrowIfNull(shape);
        shape.Name = kind + " " + shape.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>Where the lines of a block are, in a body that starts at its top.</summary>
/// <param name="Top">The top of the body in the coordinates of the frame.</param>
/// <param name="Bottom">The bottom.</param>
/// <param name="Paragraphs">The exact line spacing, or <see langword="null"/>, and the space in front of each paragraph, in points.</param>
internal sealed record TextFlow(double Top, double Bottom, IReadOnlyList<(double? LineSpacing, double SpaceBefore)> Paragraphs);

/// <summary>Writes blocks of text into the text model (T31.17.07, spec 31 FR-IMP-317..322, SR-IMP-011..015).</summary>
/// <param name="options">The options.</param>
/// <param name="attributes">The formats of the characters.</param>
/// <param name="paint">Makes the fills.</param>
internal sealed class TextBoxBuilder(TextConversionOptions options, RunAttributes attributes, TextPaint paint)
{
    // FR-IMP-317: how much wider the box is than the lines, relative to the size, so that rounding does not break them.
    private const double Widening = 0.02;

    // FR-IMP-322.
    private const long SizeStep = 10;
    private const double MinSize = 1;
    private const double MaxSize = 4000;

    // The range of ST_TextSpacingPoint, ST_TextMargin and ST_TextPoint (ECMA-376 part 1, sections 20.1.10.78, 20.1.10.72 and 20.1.10.74).
    private const double MaxSpacing = 1584;
    private const double MaxMargin = 4032;
    private const double MaxCharacterSpacing = 4000;

    // Less space is lost in the rounding to hundredths of a point.
    private const double MinSpaceBefore = 0.05;

    // PowerPoint puts at least this part of an exact line above the baseline (spec 12 section 6.11.2).
    private const double AboveBaseline = 0.75;
    private const int SpacingSteps = 4;

    // Text.MaxRunLength and Text.MaxItemsPerParagraph of spec 11 section 8, with room to spare.
    private const int MaxRunLength = 1_000_000;
    private const int MaxRuns = 90_000;

    /// <summary>Makes the text box of a block.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The text box.</returns>
    public TextItem Create(TextBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return new TextBoxItem(this, block, PlaceLines(block));
    }

    /// <summary>
    /// Finds the top of a body and the spaces in it that put every line where the page has it. The lines are placed as PowerPoint does (spec 12 section 6.11.2).
    /// </summary>
    /// <param name="block">The block.</param>
    /// <returns>The place of the lines.</returns>
    public TextFlow PlaceLines(TextBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        List<(double? LineSpacing, double SpaceBefore)> result = [];
        double[] spacings = [.. block.Paragraphs.Select(static paragraph => paragraph.LineSpacing).OfType<double>().Order()];
        double top = 0;
        double bottom = 0;
        for (int i = 0; i < block.Paragraphs.Count; i++)
        {
            TextParagraph paragraph = block.Paragraphs[i];
            LineSegmentMetrics[] segments = GetSegments(paragraph.Lines[0]);
            double? spacing = paragraph.LineSpacing is { } exact ? Round(exact) : null;
            if (paragraph.Lines.Count == 1 && spacings.Length != 0 && Math.Abs(spacings[spacings.Length / 2] - Compute(segments, null).SingleHeightPt) < paragraph.Lines[0].Size / 2)
            {
                // One line shows no spacing; it gets that of its neighbors when it has about their size.
                spacing = Round(spacings[spacings.Length / 2]);
            }

            double baseline = block.Frame.IsVertical ? GetMiddle(paragraph.Lines[0]) : paragraph.Lines[0].Baseline;
            double first = GetPlace(segments, spacing, block.Frame.IsVertical);
            double before = 0;
            if (i == 0)
            {
                top = baseline - first;
                bottom = top;
            }
            else
            {
                before = baseline - first - bottom;
                if (before < 0 && paragraph.Lines.Count == 1)
                {
                    spacing = FindSpacing(segments, baseline - bottom, block.Frame.IsVertical);
                    before = 0;
                }

                before = before < MinSpaceBefore ? 0 : Round(Math.Min(before, MaxSpacing));
            }

            result.Add((spacing, before));
            bottom += before;
            foreach (TextLine line in paragraph.Lines)
            {
                bottom += spacing ?? Compute(GetSegments(line), null).HeightPt;
            }
        }

        return new TextFlow(top, bottom, result);
    }

    /// <summary>Writes the paragraphs of a block.</summary>
    /// <param name="body">The body, whose paragraphs are replaced.</param>
    /// <param name="block">The block.</param>
    /// <param name="flow">The place of its lines.</param>
    public void Write(TextBody body, TextBlock block, TextFlow flow)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(flow);
        for (int i = 0; i < block.Paragraphs.Count; i++)
        {
            Paragraph paragraph = i == 0 && body.Paragraphs.Count != 0 ? body.Paragraphs[0] : body.AddParagraph(new Paragraph());
            Write(paragraph, block.Paragraphs[i], block, flow.Paragraphs[i]);
        }
    }

    /// <summary>Gets the text of a block, its paragraphs separated by line ends.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The text.</returns>
    public string GetText(TextBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return string.Join('\n', block.Paragraphs.Select(paragraph => string.Concat(attributes.CreateRuns(paragraph).Select(static run => run.Text))));
    }

    private static double Round(double points)
    {
        return Math.Round(points, 2, MidpointRounding.AwayFromZero);
    }

    private static LineMetrics Compute(LineSegmentMetrics[] segments, double? spacing)
    {
        return LineMetrics.Compute(
            segments, spacing is { } points ? new LayoutSpacing(true, (float)points) : new LayoutSpacing(false, 1), 0, LayoutFontAlignment.Auto, LayoutCompatibility.PowerPoint);
    }

    // How far the baseline of a line is below its top; in vertical text the middle of the font height, on which all characters stand (spec 12 section 6.12.4).
    private static double GetPlace(LineSegmentMetrics[] segments, double? spacing, bool isVertical)
    {
        LineMetrics metrics = Compute(segments, spacing);
        return isVertical ? metrics.BaselinePt + ((metrics.DescentPt - metrics.AscentPt) / 2) : metrics.BaselinePt;
    }

    // The exact spacing with which the baseline of a line is this far below its top.
    private static double FindSpacing(LineSegmentMetrics[] segments, double baseline, bool isVertical)
    {
        double spacing = Math.Max(MinSize, baseline / AboveBaseline);
        for (int i = 0; i < SpacingSteps; i++)
        {
            spacing = Math.Clamp(spacing + baseline - GetPlace(segments, spacing, isVertical), MinSize, MaxSpacing);
        }

        return Round(spacing);
    }

    private static Length ToSize(double points)
    {
        long hundredths = (long)Math.Round(Math.Clamp(points, MinSize, MaxSize) * 100 / SizeStep, MidpointRounding.AwayFromZero) * SizeStep;
        return new Length(hundredths * Length.EmuPerCentipoint);
    }

    private static Length ToMargin(double points)
    {
        return Length.FromPoints(Math.Clamp(points, -MaxMargin, MaxMargin));
    }

    private static string GetFamily(PdfFont font, SubstituteFont? substitute)
    {
        string family = substitute?.Family ?? font.Descriptor.FontFamily ?? font.Names.Family;
        family = GlyphBoxes.Clean(family).Trim();
        return family.Length == 0 ? "Arial" : family;
    }

    private SubstituteFont? FindFont(PdfFont font)
    {
        return options.FindFont?.Invoke(font) ?? font.Substitute;
    }

    // The middle of a column: that of its upright characters, else that of the font height of the text that lies on its side.
    private double GetMiddle(TextLine line)
    {
        foreach (GlyphBox glyph in line.Glyphs)
        {
            if (glyph.Middle is { } middle && glyph.Baseline == line.Baseline)
            {
                return middle;
            }
        }

        LineSegmentMetrics metrics = GetSegments(line)[0];
        return line.Baseline - ((metrics.AscentPt - metrics.DescentPt) / 2);
    }

    private LineSegmentMetrics[] GetSegments(TextLine line)
    {
        List<LineSegmentMetrics> segments = [];
        GlyphBox? last = null;
        foreach (GlyphBox glyph in line.Glyphs)
        {
            if (glyph.IsSpace || (last is not null && last.Mark.Font == glyph.Mark.Font && last.Size == glyph.Size && last.Baseline == glyph.Baseline))
            {
                continue;
            }

            last = glyph;
            RunStyle style = attributes.GetStyle(line, glyph);
            LineSegmentMetrics metrics = LineSegmentMetrics.Get(FindFont(style.Font)?.Face, style.Size) with { Reduction = style.Rise == 0 ? 1 : RunAttributes.ScriptScale };
            if (!segments.Contains(metrics))
            {
                segments.Add(metrics);
            }
        }

        return [.. segments];
    }

    private void Write(Paragraph target, TextParagraph source, TextBlock block, (double? LineSpacing, double SpaceBefore) spacing)
    {
        ParagraphProperties properties = target.Properties;
        properties.Alignment = source.Alignment;
        properties.MarginLeft = ToMargin(source.Margin);
        properties.Indent = ToMargin(source.Indent);
        if (source.EndMargin > 0)
        {
            properties.MarginRight = ToMargin(source.EndMargin);
        }

        properties.RightToLeft = source.IsRightToLeft;
        if (source.Level > 0)
        {
            properties.Level = source.Level;
        }

        if (spacing.LineSpacing is { } exact)
        {
            properties.LineSpacing = TextSpacing.FromPoints(Length.FromPoints(Math.Clamp(exact, 0, MaxSpacing)));
        }

        if (spacing.SpaceBefore > 0)
        {
            properties.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(spacing.SpaceBefore));
        }

        IReadOnlyList<ReconstructedRun> runs = attributes.CreateRuns(source);
        if (source.Marker is { } marker)
        {
            WriteMarker(properties, marker, source.Lines[0], runs, block.Frame);
        }

        RunProperties? last = null;
        for (int i = 0; i < runs.Count; i++)
        {
            // Damaged files can change the format with every glyph.
            last = i < MaxRuns || last is null ? CreateProperties(runs[i], block.Frame) : last;
            string text = runs[i].Text;
            for (int start = 0; start < text.Length;)
            {
                int length = Math.Min(MaxRunLength, text.Length - start);
                length -= start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]) ? 1 : 0;
                _ = target.AppendRun(text.Substring(start, length), last);
                start += length;
            }
        }
    }

    private void WriteMarker(ParagraphProperties properties, ListMarker marker, TextLine line, IReadOnlyList<ReconstructedRun> runs, TextFrame frame)
    {
        RunStyle style = attributes.GetStyle(line, marker.Glyph);
        if (marker.Character is { } character)
        {
            properties.BulletFont = new BulletTypeface.Explicit(new TextFont(GetFamily(style.Font, marker.IsFont ? null : FindFont(style.Font))));
            properties.Bullet = new Bullet.Character(character);
        }
        else
        {
            properties.Bullet = new Bullet.AutoNumber(marker.Scheme, marker.StartAt);
        }

        // A bullet has the color and the size of the first run unless it declares others.
        if (runs.Count == 0 || frame.IsInvisible)
        {
            return;
        }

        RunStyle text = runs[0].Style;
        if (style.Fill is { Pattern: null } fill && style.Fill != text.Fill)
        {
            properties.BulletColor = new BulletColor.Explicit(TextPaint.ToColor(fill.Color, style.Alpha));
        }

        double size = style.Size / text.Size;
        if (size is >= 0.25 and <= 4 && Math.Abs(size - 1) > 0.05)
        {
            properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(Math.Round(size * 100)));
        }
    }

    private RunProperties CreateProperties(ReconstructedRun run, TextFrame frame)
    {
        RunStyle style = run.Style;
        SubstituteFont? substitute = FindFont(style.Font);
        var font = new TextFont(GetFamily(style.Font, substitute));
        var properties = new RunProperties
        {
            Size = ToSize(style.Size),
            Bold = style.IsBold,
            Italic = style.IsItalic,
            Dirty = false,
            Fill = paint.CreateFill(style, run.Bounds, frame),
            Latin = font,
        };
        if (style.Language is { } language)
        {
            properties.Language = language;
        }

        if (style.IsUnderlined)
        {
            properties.Underline = TextUnderline.Single;
        }

        if (style.IsStruck)
        {
            properties.Strike = TextStrike.Single;
        }

        if (style.Rise != 0)
        {
            properties.Baseline = Ratio.FromFraction(Math.Clamp(style.Rise, -1, 1));
        }

        if (style.Spacing != 0)
        {
            properties.Spacing = Length.FromPoints(Math.Clamp(style.Spacing, -MaxCharacterSpacing, MaxCharacterSpacing));
        }

        if (paint.CreateOutline(style, run.Bounds, frame) is { } outline)
        {
            properties.Outline = outline;
        }

        SetFonts(properties, run.Text, font);
        if (style.Link is { } link && options.CreateLink?.Invoke(link) is { } hyperlink)
        {
            properties.ClickHyperlink = hyperlink;
        }

        return properties;
    }

    // PowerPoint picks the font of each character by its script (spec 12 section 6.3), so every font that the text needs is named.
    private static void SetFonts(RunProperties properties, string text, TextFont font)
    {
        var slots = new FontSlot[text.Length];
        CoreUnicode.ClassifyFontSlots(text, slots);
        if (slots.AsSpan().Contains(FontSlot.EastAsian))
        {
            properties.EastAsian = font;
        }

        if (slots.AsSpan().Contains(FontSlot.ComplexScript))
        {
            properties.ComplexScript = font;
        }

        if (text.AsSpan().ContainsAnyInRange('\uF020', '\uF0FF'))
        {
            properties.Symbol = font;
        }
    }

    private sealed class TextBoxItem(TextBoxBuilder builder, TextBlock block, TextFlow flow)
        : TextItem(block.Lines.Min(static line => line.Order), builder.GetText(block), block.Lines.SelectMany(static line => line.Glyphs))
    {
        public override TextBlock? Block => block;

        private readonly PdfRectangle _box = GetBox(block, flow);

        public override PdfRectangle Bounds
        {
            get
            {
                TextFrame frame = block.Frame;
                return PdfRectangle.Around([frame.ToSlide(_box.X0, _box.Y0), frame.ToSlide(_box.X1, _box.Y0), frame.ToSlide(_box.X1, _box.Y1), frame.ToSlide(_box.X0, _box.Y1)]);
            }
        }

        public override Shape AddTo(ShapeCollection shapes)
        {
            ArgumentNullException.ThrowIfNull(shapes);
            TextFrame frame = block.Frame;
            PdfPoint center = frame.ToSlide((_box.X0 + _box.X1) / 2, (_box.Y0 + _box.Y1) / 2);

            // Vertical text runs down in a box that is not turned.
            double width = frame.IsVertical ? _box.Height : _box.Width;
            double height = frame.IsVertical ? _box.Width : _box.Height;
            double rotation = (((frame.Angle - (frame.IsVertical ? 90 : 0)) % 360) + 360) % 360;
            Length x = PageToSlideTransform.ToEmu(center.X - (width / 2));
            Length y = PageToSlideTransform.ToEmu(center.Y - (height / 2));

            // AddTextBox would give the box the default of the theme for text boxes: a style, effects, columns and formats of paragraphs that the page does not have.
            var shape = new AutoShape
            {
                IsTextBox = Placeholder is null,
                DeclaredGeometry = PresetGeometry.Create(PresetShape.Rectangle),
                DeclaredTransform = new DeclaredTransform(
                    new Point2D(x, y), new Size2D(PageToSlideTransform.ToEmu(width), PageToSlideTransform.ToEmu(height)), rotation == 0 ? null : Angle.FromDegrees(rotation), null, null),
            };
            if (Placeholder is { } empty)
            {
                _ = shapes.Remove(empty);
                shape.Placeholder = empty.Placeholder;
                shape.Name = empty.Name;
            }

            shapes.Add(shape);
            if (Placeholder is null)
            {
                SetName(shape, "TextBox");
            }

            shape.Format.Fill = Fill.None;
            shape.Format.Line = new LineProperties(fill: Fill.None);
            TextBody body = shape.EnsureTextBody();
            TextBodyProperties properties = body.Properties;
            properties.Wrap = block.Paragraphs.Any(static paragraph => paragraph.Lines.Count > 1) ? TextWrapping.Square : TextWrapping.None;
            properties.InsetLeft = properties.InsetTop = properties.InsetRight = properties.InsetBottom = Length.Zero;
            properties.Anchor = TextAnchor.Top;
            properties.RightToLeftColumns = false;
            properties.Autofit = new Autofit.None();
            if (frame.IsVertical)
            {
                properties.VerticalType = VerticalTextKind.EastAsianVertical;
            }

            builder.Write(body, block, flow);
            if (Placeholder is not null)
            {
                SemanticPlaceholderMapper.Detach(shape, body);
            }

            return shape;
        }

        // The room that keeps lines from breaking is where they end, so the text stays where it is.
        private static PdfRectangle GetBox(TextBlock block, TextFlow flow)
        {
            double room = Widening * block.Lines.Max(static line => line.Size);
            TextAlignment alignment = block.Paragraphs[0].Alignment;
            double left = alignment == TextAlignment.Right ? room : alignment == TextAlignment.Center ? room / 2 : 0;
            bool isMixed = block.Paragraphs.Any(paragraph => paragraph.Alignment != alignment);
            left = isMixed ? room / 2 : left;
            return new PdfRectangle(block.Left - left, flow.Top, block.Right + room - left, Math.Max(flow.Bottom, flow.Top));
        }
    }
}
