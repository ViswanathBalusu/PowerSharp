// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Equations;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Unicode;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Text;

/// <summary>Measures the inline objects of a text body: equations and preserved content.</summary>
internal interface IInlineObjectMeasurer
{
    /// <summary>Gets the size of an object.</summary>
    /// <param name="item">The <see cref="MathItem"/> or <see cref="PreservedInline"/>.</param>
    /// <param name="surrounding">The formatting of the text before the object.</param>
    InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding);

    /// <summary>Gets the size of an object in a paragraph of a given width; display math is as wide as its paragraph (FR-MTH-189).</summary>
    /// <param name="item">The <see cref="MathItem"/> or <see cref="PreservedInline"/>.</param>
    /// <param name="surrounding">The formatting of the text before the object.</param>
    /// <param name="availableWidthPt">The width of the lines of the paragraph in points.</param>
    InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding, float availableWidthPt)
    {
        return Measure(item, surrounding);
    }
}

/// <summary>An inline object with what it was measured with, so that it can be drawn from the same layout.</summary>
/// <param name="Item">The object.</param>
/// <param name="Surrounding">The formatting of the text around it.</param>
/// <param name="AvailableWidthPt">The width of the lines of its paragraph.</param>
/// <param name="Style">The style of the text around it.</param>
internal readonly record struct InlineObjectSource(InlineItem Item, EffectiveRunProperties Surrounding, float AvailableWidthPt, LayoutRunStyle Style);

/// <summary>What a style key of the layout stands for: the formatting that paints the text, and for a bullet its own color.</summary>
/// <param name="Run">The effective formatting: fill, outline, effects, highlight, the line and fill of an underline and the hyperlinks.</param>
/// <param name="IsBullet">Whether the key is that of a bullet, which has no highlight, underline or hyperlink.</param>
/// <param name="BulletColor">The color of a bullet; <see langword="null"/> means the fill of <paramref name="Run"/>.</param>
internal readonly record struct TextPaintSource(EffectiveRunProperties Run, bool IsBullet = false, ColorSpec? BulletColor = null);

/// <summary>
/// Builds the input of text layout from the effective values of text bodies (chapter 12 section 3.4, FR-LYT-190, IR-LYT-003). It is the only place where layout and the model meet.
/// </summary>
/// <remarks>
/// One builder serves the text bodies of one page while the presentation does not change; it is not thread-safe. Its style keys, object handles and picture handles are indexes into
/// <see cref="Paints"/>, <see cref="Objects"/> and <see cref="Pictures"/>. Runs with equal effective values share one <see cref="LayoutRunStyle"/>. Values of a file that are not in the
/// schema (the <c>Unknown</c> members) count as the default of the schema. The margins and the anchor of a table cell belong to the cell: its caller replaces them in
/// <see cref="TextLayoutInput.Box"/>.
/// </remarks>
internal sealed class TextLayoutInputBuilder
{
    private const string Wingdings = "Wingdings";

    // The codes of the circled numbers 1 in Wingdings, in the private-use range of symbol fonts; 2 to 10 follow.
    private const char WingdingsWhiteOne = '\uF081';
    private const char WingdingsBlackOne = '\uF08C';

    private readonly FieldContext? _fields;
    private readonly IInlineObjectMeasurer _measurer;
    private readonly Dictionary<EffectiveRunProperties, LayoutRunStyle> _runStyles = [];
    private readonly Dictionary<BulletKey, LayoutRunStyle> _bulletStyles = [];
    private readonly List<TextPaintSource> _paints = [];
    private readonly Dictionary<ColorSpec, int> _highlights = [];
    private readonly List<InlineItem> _objects = [];
    private readonly List<InlineObjectSource> _objectSources = [];
    private readonly List<ImageReference> _pictures = [];
    private EffectiveTheme? _theme;
    private ThemeScriptMap? _majorScripts;
    private ThemeScriptMap? _minorScripts;

    /// <summary>Initializes a builder.</summary>
    /// <param name="fields">What fields are evaluated with, or <see langword="null"/> for the context of the page of each body. Pass the context of the slide for the bodies of its layout and master.</param>
    /// <param name="measurer">Measures inline objects, or <see langword="null"/> to reserve one em square for an equation and nothing for preserved content.</param>
    internal TextLayoutInputBuilder(FieldContext? fields = null, IInlineObjectMeasurer? measurer = null)
    {
        _fields = fields;
        _measurer = measurer ?? DefaultMeasurer.Instance;
    }

    /// <summary>Gets what the style keys stand for.</summary>
    internal IReadOnlyList<TextPaintSource> Paints => _paints;

    /// <summary>Gets what the object handles stand for.</summary>
    internal IReadOnlyList<InlineItem> Objects => _objects;

    /// <summary>Gets what each inline object was measured with, by its ID.</summary>
    internal IReadOnlyList<InlineObjectSource> ObjectSources => _objectSources;

    /// <summary>Gets what the picture handles of bullets stand for.</summary>
    internal IReadOnlyList<ImageReference> Pictures => _pictures;

    /// <summary>Builds the input of a text body. The body is not changed.</summary>
    /// <param name="body">The body.</param>
    /// <param name="textRectangle">The size of the text rectangle of the shape in points, before the insets.</param>
    /// <param name="shapeRotationDegrees">The rotation of the shape on the page.</param>
    internal TextLayoutInput Build(TextBody body, SizeF textRectangle, float shapeRotationDegrees = 0)
    {
        ArgumentNullException.ThrowIfNull(body);
        UseTheme(TextScope.Of(body).Theme);
        SlideBase? page = PageOf(body);
        FieldContext fields = _fields ?? (page is null ? new FieldContext() : FieldContext.For(page));
        TextBoxSettings box = BuildBox(body, shapeRotationDegrees);
        float contentWidth = ContentWidth(box, textRectangle);
        var paragraphs = new LayoutParagraph[body.Paragraphs.Count];
        for (int i = 0; i < paragraphs.Length; i++)
        {
            paragraphs[i] = BuildParagraph(body.Paragraphs[i], i, fields, contentWidth);
        }

        return new TextLayoutInput
        {
            TextRectangle = textRectangle,
            Box = box,
            Paragraphs = paragraphs,
            Kinsoku = page?.HomePresentation.Kinsoku is { } kinsoku
                ? new KinsokuSet(kinsoku.Language ?? string.Empty, kinsoku.InvalidLineStartChars, kinsoku.InvalidLineEndChars)
                : null,
        };
    }

    // The width of a line before the margins of a paragraph: the rectangle without the insets, in one of the columns. In vertical text the lines run along the height.
    private static float ContentWidth(TextBoxSettings box, SizeF textRectangle)
    {
        float width = box.VerticalType == LayoutVerticalType.Horizontal
            ? textRectangle.Width - box.InsetLeftPt - box.InsetRightPt
            : textRectangle.Height - box.InsetTopPt - box.InsetBottomPt;
        return Math.Max(0, (width - ((box.ColumnCount - 1) * box.ColumnSpacingPt)) / box.ColumnCount);
    }

    private static SlideBase? PageOf(TextBody body)
    {
        for (ModelNode? node = body.Owner; node is not null; node = node.Parent)
        {
            if (node is SlideBase page)
            {
                return page;
            }
        }

        return null;
    }

    private static TextBoxSettings BuildBox(TextBody body, float shapeRotationDegrees)
    {
        EffectiveTextBodyProperties values = body.GetEffective();
        return new TextBoxSettings
        {
            InsetLeftPt = Points(values.InsetLeft),
            InsetTopPt = Points(values.InsetTop),
            InsetRightPt = Points(values.InsetRight),
            InsetBottomPt = Points(values.InsetBottom),
            Wrap = values.Wrap != TextWrapping.None,
            Anchor = values.Anchor == TextAnchor.Unknown ? default : (LayoutAnchor)values.Anchor,
            AnchorCenter = values.AnchorCenter,
            VerticalType = values.VerticalType == VerticalTextKind.Unknown ? default : (LayoutVerticalType)values.VerticalType,
            VerticalOverflow = values.VerticalOverflow == TextVerticalOverflow.Unknown ? default : (LayoutVerticalOverflow)values.VerticalOverflow,
            HorizontalOverflow = values.HorizontalOverflow == TextHorizontalOverflow.Unknown ? default : (LayoutHorizontalOverflow)values.HorizontalOverflow,
            ColumnCount = Math.Max(1, values.ColumnCount),
            ColumnSpacingPt = Points(values.ColumnSpacing),
            RightToLeftColumns = values.RightToLeftColumns,
            RotationDegrees = (float)values.Rotation.Degrees,
            Upright = values.Upright,
            ShapeRotationDegrees = shapeRotationDegrees,
            SpaceFirstLastParagraph = values.SpaceFirstLastParagraph,
            CompatibleLineSpacing = values.CompatibleLineSpacing,
            FromWordArt = values.FromWordArt,
            ForceAntialias = values.ForceAntialias,
            Autofit = values.Autofit switch
            {
                Autofit.Normal normal => new LayoutAutofit(
                    LayoutAutofitKind.Normal,
                    (float)(normal.FontScale?.ToFraction() ?? 1),
                    (float)(normal.LineSpacingReduction?.ToFraction() ?? 0),
                    body.IsLayoutDirty),
                Autofit.Shape => new LayoutAutofit(LayoutAutofitKind.Shape, IsStale: body.IsLayoutDirty),
                _ => LayoutAutofit.None,
            },
            Warp = values.Warp is { Preset: not (TextWarpPreset.NoShape or TextWarpPreset.Unknown) } warp ? BuildWarp(warp) : null,
        };
    }

    private static LayoutWarp BuildWarp(TextWarp warp)
    {
        var adjustments = new KeyValuePair<string, string>[warp.Adjustments.Count];
        for (int i = 0; i < adjustments.Length; i++)
        {
            GeometryGuide guide = warp.Adjustments[i];
            adjustments[i] = new KeyValuePair<string, string>(guide.Name, guide.Formula.Text);
        }

        return new LayoutWarp(TextTokens.WarpPreset.ToToken(warp.Preset), adjustments);
    }

    private LayoutParagraph BuildParagraph(Paragraph paragraph, int index, FieldContext fields, float contentWidth)
    {
        EffectiveParagraphProperties values = paragraph.GetEffective();
        IReadOnlyList<InlineItem> items = paragraph.Items;
        LayoutInline[] inlines = items.Count == 0 ? [] : new LayoutInline[items.Count];
        int count = 0;
        int offset = 0;
        EffectiveRunProperties? previous = null;
        EffectiveRunProperties? first = null;
        for (int i = 0; i < items.Count; i++)
        {
            InlineItem item = items[i];
            int length = item.AgentLength;
            switch (item)
            {
                case Run run when length > 0:
                    previous = run.GetEffective();
                    first ??= previous;
                    inlines[count++] = new LayoutInline.Text(run.Text, StyleOf(previous), offset, length);
                    break;
                case TextField field:
                    string value = field.Evaluate(fields);
                    if (value.Length > 0)
                    {
                        previous = field.GetEffective();
                        first ??= previous;
                        inlines[count++] = new LayoutInline.Text(value, StyleOf(previous), offset, length, IsField: true);
                    }

                    break;
                case LineBreak lineBreak:
                    inlines[count++] = new LayoutInline.Break(StyleOf(lineBreak.GetEffective()), offset);
                    break;
                case MathItem or PreservedInline:
                    EffectiveRunProperties surrounding = previous ?? values.DefaultRun;
                    float availableWidth = Math.Max(0, contentWidth - Points(values.MarginLeft) - Points(values.MarginRight) - Math.Max(0, Points(values.Indent)));
                    LayoutRunStyle objectStyle = StyleOf(surrounding);
                    inlines[count++] = new LayoutInline.Object(_measurer.Measure(item, surrounding, availableWidth), _objects.Count, objectStyle, offset) { SourceLength = length };
                    _objects.Add(item);
                    _objectSources.Add(new InlineObjectSource(item, surrounding, availableWidth, objectStyle));
                    break;
                default:
                    break; // An empty run shows nothing.
            }

            offset += length;
        }

        if (count < inlines.Length)
        {
            Array.Resize(ref inlines, count);
        }

        EffectiveRunProperties end = paragraph.GetEffectiveEndProperties();
        LayoutBullet? bullet = values.Bullet.IsVisible ? BuildBullet(paragraph, values.Bullet, first ?? end) : null;
        return new LayoutParagraph(BuildParagraphStyle(values), inlines, StyleOf(end), bullet, index)
        {
            // PowerPoint always writes the language when it writes a:endParaRPr.
            HasEndStyle = paragraph.EndProperties is { Language: not null } or { Size: not null } or { Latin: not null },
        };
    }

    private static LayoutParagraphStyle BuildParagraphStyle(EffectiveParagraphProperties values)
    {
        return new LayoutParagraphStyle
        {
            Level = values.Level,
            MarginLeftPt = Points(values.MarginLeft),
            MarginRightPt = Points(values.MarginRight),
            IndentPt = Points(values.Indent),
            Alignment = values.Alignment == TextAlignment.Unknown ? default : (LayoutAlignment)values.Alignment,
            DefaultTabSizePt = Points(values.DefaultTabSize),
            RightToLeft = values.RightToLeft,
            EastAsianLineBreak = values.EastAsianLineBreak,
            LatinLineBreak = values.LatinLineBreak,
            HangingPunctuation = values.HangingPunctuation,
            FontAlignment = values.FontAlignment == FontAlignment.Unknown ? default : (LayoutFontAlignment)values.FontAlignment,
            LineSpacing = Spacing(values.LineSpacing),
            SpaceBefore = Spacing(values.SpaceBefore),
            SpaceAfter = Spacing(values.SpaceAfter),
            TabStops = BuildTabStops(values.TabStops),
        };
    }

    // A file may list its tab stops in any order.
    private static LayoutTabStop[] BuildTabStops(IReadOnlyList<TabStop> tabStops)
    {
        if (tabStops.Count == 0)
        {
            return [];
        }

        return
        [
            .. tabStops
                .OrderBy(static tab => tab.Position.Emu)
                .Select(static tab => new LayoutTabStop(Points(tab.Position), tab.Alignment == TabAlignment.Unknown ? default : (LayoutTabAlignment)tab.Alignment)),
        ];
    }

    private LayoutRunStyle StyleOf(EffectiveRunProperties values)
    {
        if (_runStyles.TryGetValue(values, out LayoutRunStyle? style))
        {
            return style;
        }

        style = new LayoutRunStyle
        {
            Fonts = new FontSlotRequests(
                RequestOf(values.Latin),
                RequestOf(values.EastAsian),
                RequestOf(values.ComplexScript),
                values.Symbol is { } symbol ? RequestOf(symbol) : null),
            SizePt = Points(values.Size),
            Bold = values.Bold,
            Italic = values.Italic,
            Caps = values.Caps == TextCaps.Unknown ? default : (LayoutCaps)values.Caps,
            SpacingPt = Points(values.Spacing),
            KerningMinSizePt = Points(values.KerningMinSize),
            BaselineShift = (float)values.Baseline.ToFraction(),
            Language = values.Language,
            AlternateLanguage = values.AlternateLanguage,
            Underline = values.Underline == TextUnderline.Unknown ? default : (UnderlineStyle)values.Underline,
            Strike = values.Strike == TextStrike.Unknown ? default : (StrikeStyle)values.Strike,
            RightToLeft = values.RightToLeft,
            Kumimoji = values.Kumimoji,
            NormalizeHeight = values.NormalizeHeight,
            HighlightKey = values.Highlight is { } highlight ? HighlightKeyOf(highlight) : null,
            StyleKey = AddPaint(new TextPaintSource(values)),
        };
        _runStyles.Add(values, style);
        return style;
    }

    private LayoutBullet BuildBullet(Paragraph paragraph, EffectiveBullet bullet, EffectiveRunProperties text)
    {
        float size = bullet.Size switch
        {
            BulletSize.Points points => Points(points.Value),
            BulletSize.Percent percent => (float)(text.Size.ToPoints() * percent.Value.ToFraction()),
            _ => Points(text.Size),
        };
        if (bullet.Picture is { } picture)
        {
            Size2D? natural = paragraph.Presentation?.Images.FindForUse(picture)?.NaturalSize;
            _pictures.Add(picture);
            return new LayoutBullet
            {
                Kind = LayoutBulletKind.Picture,
                Style = BulletStyleOf(new BulletKey(text, bullet.Color, null, size)),
                PictureId = _pictures.Count - 1,
                PictureAspectRatio = natural is { Width.Emu: > 0, Height.Emu: > 0 } known ? (float)((double)known.Width.Emu / known.Height.Emu) : 1,
            };
        }

        string logical = bullet.Character ?? bullet.Label ?? string.Empty;
        string? circled = CircledNumber(bullet);
        FontSlotRequest? font = circled is not null ? new FontSlotRequest(Wingdings)
            : bullet is { FontFollowsText: false, Font: { } own } ? RequestOf(own)
            : null;
        return new LayoutBullet
        {
            Kind = LayoutBulletKind.Text,
            Text = circled ?? logical,
            LogicalText = logical,
            Style = BulletStyleOf(new BulletKey(text, bullet.Color, font, size)),
        };
    }

    // PowerPoint draws these two schemes with Wingdings (spec 11 section 6.3); they repeat every 10 numbers.
    private static string? CircledNumber(EffectiveBullet bullet)
    {
        char? one = bullet.Scheme switch
        {
            AutoNumberScheme.CircleNumWdBlackPlain => WingdingsBlackOne,
            AutoNumberScheme.CircleNumWdWhitePlain => WingdingsWhiteOne,
            _ => null,
        };
        return one is { } start && bullet.Number is { } number ? ((char)(start + ((number - 1) % 10))).ToString() : null;
    }

    // A bullet looks like the first run of the text, but has none of its lines, capitals, spacing or offset. A font of its own serves every slot.
    private LayoutRunStyle BulletStyleOf(BulletKey key)
    {
        if (_bulletStyles.TryGetValue(key, out LayoutRunStyle? style))
        {
            return style;
        }

        LayoutRunStyle text = StyleOf(key.Text);
        style = text with
        {
            Fonts = key.Font is { } font ? new FontSlotRequests(font, font, font, font) : text.Fonts,
            SizePt = key.SizePt,
            Caps = LayoutCaps.None,
            SpacingPt = 0,
            BaselineShift = 0,
            Underline = UnderlineStyle.None,
            Strike = StrikeStyle.None,
            StyleKey = AddPaint(new TextPaintSource(key.Text, IsBullet: true, key.Color)),
        };
        _bulletStyles.Add(key, style);
        return style;
    }

    private int HighlightKeyOf(ColorSpec color)
    {
        if (!_highlights.TryGetValue(color, out int key))
        {
            key = _highlights.Count;
            _highlights.Add(color, key);
        }

        return key;
    }

    private int AddPaint(TextPaintSource paint)
    {
        _paints.Add(paint);
        return _paints.Count - 1;
    }

    private FontSlotRequest RequestOf(ResolvedTextFont font)
    {
        return new FontSlotRequest(font.Typeface, font.ThemeReference switch
        {
            null => null,
            ThemeFontRef.MajorLatin or ThemeFontRef.MajorEastAsian or ThemeFontRef.MajorComplexScript => _majorScripts,
            _ => _minorScripts,
        });
    }

    // Styles made for one theme are not valid for another: the theme script fonts are part of them.
    private void UseTheme(EffectiveTheme? theme)
    {
        if (ReferenceEquals(theme, _theme))
        {
            return;
        }

        _theme = theme;
        _runStyles.Clear();
        _bulletStyles.Clear();
        _highlights.Clear();
        FontScheme? fonts = theme?.Fonts;
        _majorScripts = MapOf(fonts?.Major);
        _minorScripts = MapOf(fonts?.Minor);
    }

    private static ThemeScriptMap? MapOf(ThemeFontCollection? fonts)
    {
        return fonts is null ? null : new ThemeScriptMap(fonts.Scripts.Select(static font => new KeyValuePair<string, string>(font.Script, font.Typeface)));
    }

    private static LayoutSpacing Spacing(TextSpacing spacing)
    {
        return spacing.Unit == TextSpacingUnit.Points
            ? new LayoutSpacing(IsPoints: true, Points(spacing.Points))
            : new LayoutSpacing(IsPoints: false, (float)spacing.Percent.ToFraction());
    }

    private static float Points(Length length)
    {
        return (float)length.ToPoints();
    }

    private readonly record struct BulletKey(EffectiveRunProperties Text, ColorSpec? Color, FontSlotRequest? Font, float SizePt);

    // For callers without fonts: an equation takes one em square. MathInlineObjectProvider measures equations where there are fonts.
    private sealed class DefaultMeasurer : IInlineObjectMeasurer
    {
        public static DefaultMeasurer Instance { get; } = new();

        public InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding)
        {
            float size = Points(surrounding.Size);
            return item is MathItem ? new InlineObjectMetrics(size, size * 0.8f, size * 0.2f) : default;
        }
    }
}
