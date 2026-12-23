// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>Turns the operand of an operator that shows text into a mark, and moves the text position (spec 31 FR-IMP-221, FR-IMP-222).</summary>
/// <param name="document">The document.</param>
/// <param name="interpreter">The interpreter, which draws the glyphs of Type 3 fonts.</param>
/// <param name="fonts">The fonts of the document.</param>
internal sealed class TextMarkBuilder(PdfDocument document, ContentInterpreter interpreter, PdfFontFactory fonts)
{
    // Glyphs of Type 3 fonts are interpreted once for each paint, up to this many.
    private const int MaxDrawings = 4096;

    private readonly PdfObjectStore _store = document.Store;
    private readonly LimitGuard _guard = document.Store.Guard;
    private readonly MarkedText _marked = new();
    private readonly Dictionary<DrawingKey, PageContent?> _drawings = [];
    private Type3Nesting _nesting = new(document.Store.Guard, document.Store.Limits);
    private long _glyphs;

    /// <summary>Gets a value that tells whether the page has more glyphs than the limit allows, so that it ends here (PS3119).</summary>
    public bool IsFull { get; private set; }

    /// <summary>Begins a page.</summary>
    public void Clear()
    {
        _marked.Clear();
        _drawings.Clear();
        _nesting = new Type3Nesting(_guard, _store.Limits);
        _glyphs = 0;
        IsFull = false;
    }

    /// <summary>Shows text.</summary>
    /// <param name="value">A string, or the array of <c>TJ</c>.</param>
    /// <param name="position">The text position, which moves behind the text.</param>
    /// <param name="state">The graphics state, with its paints read.</param>
    /// <param name="scope">The marked-content sequence, or <see langword="null"/>.</param>
    /// <param name="isVisible">Whether optional content is visible here; the position moves in any case.</param>
    /// <param name="resources">The resources of the content.</param>
    /// <returns>The mark, or <see langword="null"/> when there is nothing to paint.</returns>
    public TextMark? Build(PdfObject value, TextPosition position, GraphicsState state, MarkedContentScope? scope, bool isVisible, PdfDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(state);
        PdfTextState text = state.Text;
        if (text.Font is null)
        {
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return null;
        }

        PdfFont font = fonts.Get((PdfObject?)text.FontReference ?? text.Font);
        PdfMatrix em = new PdfMatrix(text.FontSize * text.HorizontalScaling / 100, 0, 0, text.FontSize, 0, 0) * position.Matrix * state.Matrix;
        em = em with { E = 0, F = 0 };
        var run = new Run(position, state, font, em, scope, isVisible && em.IsInvertible, resources, ImmutableArray.CreateBuilder<TextGlyph>());
        if (value.AsString() is { } single)
        {
            Show(run, single);
        }
        else if (value.AsArray() is { } array)
        {
            foreach (PdfObject item in array.Items)
            {
                if (IsFull)
                {
                    break;
                }

                if (item.AsString() is { } part)
                {
                    Show(run, part);
                }
                else if (item.AsNumber() is { } number && double.IsFinite(number))
                {
                    PdfPoint move = VerticalText.GetAdjustment(number, text, font.IsVertical);
                    position.Advance(move.X, move.Y);
                }
            }
        }

        if (run.Glyphs.Count == 0)
        {
            return null;
        }

        if (RenderModes.Clips(text.RenderingMode))
        {
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfClipApproximated);
        }

        return new TextMark(state, scope, font, em, run.Glyphs.DrainToImmutable());
    }

    private void Show(in Run run, PdfString value)
    {
        ReadOnlySpan<byte> bytes = value.Bytes;
        PdfTextState text = run.State.Text;
        ImportLimit limit = _store.Limits[PdfLimitKind.MaxGlyphsPerPage];
        while (!bytes.IsEmpty)
        {
            if (_glyphs >= limit.Value)
            {
                _ = _guard.Check(limit, _glyphs + 1);
                IsFull = true;
                return;
            }

            _glyphs++;
            PdfCode code = run.Font.ReadCode(bytes);
            bytes = bytes[code.Length..];
            PdfGlyph glyph = run.Font.GetGlyph(code);
            PdfPoint offset = VerticalText.GetOrigin(glyph, text, run.Font.IsVertical);
            PdfPoint move = VerticalText.GetDisplacement(glyph, text, run.Font.IsVertical, code.IsWordSpace);
            if (run.IsPainted)
            {
                PdfPoint start = Place(run, 0, 0);
                PdfPoint origin = Place(run, offset.X, offset.Y);
                PdfPoint end = Place(run, move.X, move.Y);
                var advance = new PdfPoint(end.X - start.X, end.Y - start.Y);
                if (double.IsFinite(origin.X) && double.IsFinite(origin.Y) && double.IsFinite(advance.X) && double.IsFinite(advance.Y))
                {
                    var placed = new TextGlyph(code.Value, glyph.GlyphId, _marked.Take(run.Scope) ?? glyph.Text, origin, advance, glyph.Width);
                    run.Glyphs.Add(run.Font is Type3Font type3 ? placed with { Drawing = Draw(type3, code, run, origin) } : placed);
                }
            }

            run.Position.Advance(move.X, move.Y);
        }
    }

    private static PdfPoint Place(in Run run, double x, double y)
    {
        return run.State.Matrix.Transform(run.Position.Matrix.Transform(x, y));
    }

    // The glyph in text space with the size of one em. What the state says about transparency and the clip is for the text as a whole.
    private PageContent? Draw(Type3Font font, in PdfCode code, in Run run, PdfPoint origin)
    {
        GraphicsState state = run.State;
        if (RenderModes.IsInvisible(state.Text.RenderingMode))
        {
            return null;
        }

        var key = new DrawingKey(font, code.Value, state.Fill, state.Stroke, state.LineWidth, state.LineCap, state.LineJoin, state.MiterLimit, state.Dash);
        bool isShared = state.Fill.Pattern is null && state.Stroke.Pattern is null;
        if (isShared && _drawings.TryGetValue(key, out PageContent? known))
        {
            return known;
        }

        GraphicsState start = state.Clone();
        start.Matrix = PdfMatrix.Identity;
        start.Clip = null;
        start.SoftMask = null;
        start.BlendMode = PdfBlendMode.Normal;
        start.FillAlpha = 1;
        start.StrokeAlpha = 1;
        if (!isShared && (run.Em with { E = origin.X, F = origin.Y }).TryInvert(out PdfMatrix toGlyph))
        {
            // Patterns stay where they are on the page.
            start.Fill = Move(start.Fill, toGlyph);
            start.Stroke = Move(start.Stroke, toGlyph);
        }

        PageContent? drawing = font.Interpret(code, interpreter, _nesting, start, run.Resources);
        if (isShared && _drawings.Count < MaxDrawings)
        {
            _drawings[key] = drawing;
        }

        return drawing;
    }

    private static PdfPaint Move(PdfPaint paint, in PdfMatrix matrix)
    {
        return paint.Pattern is { } pattern ? paint with { Pattern = pattern with { Matrix = pattern.Matrix * matrix } } : paint;
    }

    private readonly record struct Run(
        TextPosition Position,
        GraphicsState State,
        PdfFont Font,
        PdfMatrix Em,
        MarkedContentScope? Scope,
        bool IsPainted,
        PdfDictionary Resources,
        ImmutableArray<TextGlyph>.Builder Glyphs);

    private readonly record struct DrawingKey(
        Type3Font Font, uint Code, PdfPaint Fill, PdfPaint Stroke, double Width, PdfLineCap Cap, PdfLineJoin Join, double MiterLimit, PdfDash Dash);
}
