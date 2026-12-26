// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// Lays out many short texts that differ only in their characters, such as the labels of a chart or the cells of a table, each on one line (NFR-CHR-005, NFR-TBL-003). The first text of printable ASCII characters goes through
/// <see cref="BodyLayouter"/>; the height of the line, the face and everything else that does not depend on the characters is taken from its result, so that a further text needs only its glyphs, its
/// width and its place. The numbers are the same to the last bit. Whatever else a caller asks of such a layout, the full layout answers, which is made at that time.
/// </summary>
/// <remarks>Safe for concurrent use: threads that ask at the same time compute equal patterns.</remarks>
internal sealed class LineLayouter
{
    // A text that comes so near to the end of its line may be broken: the line breaker decides, in steps of its own.
    private const float LineEndMargin = 1;

    // Longer texts are laid out as any other.
    private const int MaxGlyphs = 64;

    private static readonly SearchValues<char> s_letters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    private readonly TextLayoutInput _input;
    private readonly IFontProvider _fonts;
    private readonly TextLayoutOptions _options;
    private readonly ParagraphShaper _shaper;

    // Letters give a text their script, and a text without any has none: one pattern for each.
    private Pattern? _words;
    private Pattern? _numbers;

    private LineLayouter(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions options)
    {
        _input = input;
        _fonts = fonts;
        _options = options;
        _shaper = new ParagraphShaper(fonts, null, options.DisableLigatures, options.Compatibility);
    }

    /// <summary>Creates a layouter for texts with the formatting of an input.</summary>
    /// <param name="input">An input with one paragraph of one text, whose characters do not matter.</param>
    /// <param name="fonts">The provider of the fonts.</param>
    /// <param name="options">The options.</param>
    /// <returns>The layouter, or <see langword="null"/> when texts with this formatting need the full layout.</returns>
    internal static LineLayouter? Create(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(options);
        TextBoxSettings box = input.Box;
        return input is { Transform: null, Paragraphs: [{ Bullet: null, Style: { RightToLeft: false, Alignment: LayoutAlignment.Left or LayoutAlignment.Center or LayoutAlignment.Right }, Inlines: [LayoutInline.Text { IsField: false } text] }] }
            && box is { ColumnCount: <= 1, AnchorCenter: false, VerticalType: LayoutVerticalType.Horizontal, Warp: null, Autofit.Kind: LayoutAutofitKind.None, VerticalOverflow: LayoutVerticalOverflow.Overflow }
            && !(box.Wrap && options.IsOptimalLineBreaking)
            && text.Style is { Caps: LayoutCaps.None, BaselineShift: 0, Underline: UnderlineStyle.None, Strike: StrikeStyle.None, HighlightKey: null, RightToLeft: false, NormalizeHeight: false, Fonts.Symbol: null }
            ? new LineLayouter(input, fonts, options)
            : null;
    }

    /// <summary>Gets a value indicating whether lines break at the end of the area. A light layout is only made of a text that does not reach it, so that all fit alike.</summary>
    internal bool Wraps => _input.Box.Wrap;

    /// <summary>Lays out a text.</summary>
    /// <param name="text">The text, not empty and without line breaks.</param>
    /// <param name="cancellationToken">Cancels a full layout.</param>
    internal TextLayout Layout(string text, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        if (text.Length > MaxGlyphs || text.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            return LayoutFully(text, isRepeated: false, cancellationToken);
        }

        ref Pattern? slot = ref (text.AsSpan().ContainsAny(s_letters) ? ref _words : ref _numbers);
        if (Volatile.Read(ref slot) is { } pattern)
        {
            return Place(text, pattern) ?? LayoutFully(text, isRepeated: false, cancellationToken);
        }

        TextLayout first = LayoutFully(text, isRepeated: false, cancellationToken);
        if (Pattern.Create(first, _shaper) is { } created && Place(text, created) is { } same && IsSame(first, same))
        {
            Volatile.Write(ref slot, created);
        }

        return first;
    }

    /// <summary>Lays out a text with all that <see cref="TextLayout"/> can tell.</summary>
    /// <param name="text">The text.</param>
    /// <param name="isRepeated">Whether the text was laid out before, so that nothing is reported once more.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    internal TextLayout LayoutFully(string text, bool isRepeated, CancellationToken cancellationToken = default)
    {
        LayoutParagraph line = _input.Paragraphs[0];
        TextLayoutInput input = _input with { Paragraphs = [line with { Inlines = [new LayoutInline.Text(text, line.Inlines[0].Style, 0, text.Length)] }] };
        return new BodyLayouter(input, _fonts, _options, isRepeated).Layout(cancellationToken);
    }

    // The steps and their order are those of ParagraphShaper.AddClusters, LineBreaker.AddLine, LineAligner.Align and BodyLayouter.CreateRun, as sums of floating-point numbers depend on them.
    private TextLayout? Place(string text, Pattern pattern)
    {
        FontFace face = pattern.Request.Face;
        foreach (char c in text)
        {
            if (!face.TryGetGlyph(c, out _))
            {
                return null;
            }
        }

        ShapedText shaped = _shaper.Shape(text, pattern.Request);
        int count = shaped.GlyphCount;
        if (count is 0 or > MaxGlyphs || shaped.Direction != TextDirection.LeftToRight || shaped.IsVertical)
        {
            return null;
        }

        ReadOnlySpan<int> sources = shaped.Clusters;
        ReadOnlySpan<GlyphPosition> positions = shaped.Positions;
        float emSize = pattern.Request.EmSize;
        float unit = emSize / face.UnitsPerEm;

        // The advance of each cluster, at the index of its first glyph.
        Span<float> widths = stackalloc float[MaxGlyphs];
        LineArea area = pattern.Area;
        float pen = area.StartPt;
        float contentEnd = pen;
        int glyphs = 0;
        int characters = 0;
        for (int glyph = 0; glyph < count;)
        {
            int first = glyph;
            int start = sources[glyph];
            float advance = 0;
            for (; glyph < count && sources[glyph] == start; glyph++)
            {
                advance += positions[glyph].XAdvance * unit;
            }

            int end = glyph < count ? sources[glyph] : text.Length;
            if (end <= start || (first == 0 && start != 0))
            {
                return null;
            }

            widths[first] = advance + pattern.SpacingPt;
            pen += widths[first];
            if (text.AsSpan(start, end - start).ContainsAnyExcept(' '))
            {
                (contentEnd, glyphs, characters) = (pen, glyph, end);
            }
        }

        if (glyphs == 0 || (_input.Box.Wrap && !(pen - area.StartPt < area.WidthPt - LineEndMargin)))
        {
            return null;
        }

        double width = contentEnd - area.StartPt;
        double left = area.StartPt + ((area.WidthPt - width) * pattern.Position);
        PositionedGlyphRun model = pattern.Run;
        Span<uint> ids = stackalloc uint[MaxGlyphs];
        Span<double> pens = stackalloc double[MaxGlyphs + 1];
        Span<PointF> offsets = stackalloc PointF[MaxGlyphs];
        Span<GlyphCluster> clusters = stackalloc GlyphCluster[MaxGlyphs];
        Span<float> advances = stackalloc float[MaxGlyphs];
        double scale = (double)emSize / face.UnitsPerEm;
        double place = left;
        for (int glyph = 0; glyph < glyphs;)
        {
            int first = glyph;
            int start = sources[glyph];
            double at = place;
            for (; glyph < glyphs && sources[glyph] == start; glyph++)
            {
                GlyphPosition position = positions[glyph];
                ids[glyph] = shaped.GlyphIds[glyph];
                pens[glyph] = at;
                offsets[glyph] = new PointF((float)(position.XOffset * scale), (float)(-position.YOffset * scale));
                at += (float)(position.XAdvance * scale);
            }

            clusters[first..glyph].Fill(new GlyphCluster(start, (glyph < count ? sources[glyph] : text.Length) - start));
            place += widths[first];
        }

        pens[glyphs] = place;
        for (int i = 0; i < glyphs; i++)
        {
            advances[i] = (float)(pens[i + 1] - pens[i]);
        }

        var run = GlyphRun.Create(
            face,
            emSize,
            ids[..glyphs],
            GlyphPositions.Create(advances[..glyphs], offsets[..glyphs]),
            new PointF((float)pens[0], model.Run.Origin.Y),
            GlyphOrientation.Horizontal,
            model.Run.BidiLevel,
            model.Run.Language,
            text[..characters],
            clusters[..glyphs]);
        LayoutLine line = pattern.Line;
        return new TextLayout(
            this,
            text,
            pattern.Layout,
            new LayoutLine(0, 0, text.Length, new RectangleF((float)left, line.Bounds.Y, (float)width, line.Bounds.Height), line.BaselinePt, line.AscentPt, line.DescentPt, line.EndReason),
            new PositionedGlyphRun(run, 0, 0, 0, characters, model.Style));
    }

    private static bool IsSame(TextLayout first, TextLayout second)
    {
        return first.Lines[0] == second.Lines[0] && first.GlyphRuns[0] == second.GlyphRuns[0] && first.ContentBounds == second.ContentBounds && (!second.HasOverflow || second.Overflow.ExcessWidthPt == 0);
    }

    /// <summary>What the texts of one kind have in common.</summary>
    /// <param name="Layout">The layout of the first of them, in full.</param>
    /// <param name="Request">What is asked of the shaper.</param>
    /// <param name="Area">Where the line may be.</param>
    /// <param name="Position">Where the line stands in the area: 0 at its start, 1 at its end.</param>
    /// <param name="SpacingPt">The character spacing.</param>
    private sealed record Pattern(TextLayout Layout, ShapingRequest Request, LineArea Area, double Position, float SpacingPt)
    {
        internal LayoutLine Line { get; } = Layout.Lines[0];

        internal PositionedGlyphRun Run { get; } = Layout.GlyphRuns[0];

        internal static Pattern? Create(TextLayout layout, ParagraphShaper shaper)
        {
            if (layout.Lines.Count != 1 || layout.GlyphRuns.Count != 1 || layout.GetPlainItem() is not { } plain)
            {
                return null;
            }

            double position = plain.Style.Alignment switch
            {
                LayoutAlignment.Center => 0.5,
                LayoutAlignment.Right => 1,
                _ => 0,
            };
            return new Pattern(layout, shaper.CreateRequest(plain.Item, plain.Item.Face!, ParagraphShaper.GetEmSize(plain.Item, 1)), plain.Area, position, plain.Item.Style.SpacingPt);
        }
    }
}

/// <summary>A list with one item, which needs no array.</summary>
/// <typeparam name="T">The item.</typeparam>
internal sealed class SingleList<T>(T item) : IReadOnlyList<T>
{
    public int Count => 1;

    public T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(index, 0);
            return item;
        }
    }

    public IEnumerator<T> GetEnumerator()
    {
        yield return item;
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
#pragma warning restore PSR003
