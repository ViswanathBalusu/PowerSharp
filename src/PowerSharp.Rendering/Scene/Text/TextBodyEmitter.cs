// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene.Warp;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Lays out and draws the text of a shape (FR-SCN-130, spec 24 section 6.6).</summary>
internal sealed class TextBodyEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.TextBody is not { } body || !PlaceholderFilter.HasContent(body))
        {
            return;
        }

        PageBuildState page = element.Page;
        var placement = TextBoxPlacement.Of(element);
        TextLayoutInput input = page.TextInputs.Build(body, placement.Size, placement.RotationDegrees);
        if (input.Box.Warp is not null)
        {
            if (TextWarpEngine.TryEmit(element, body, input, placement))
            {
                return;
            }
        }
        else
        {
            TextWarpEngine.ReportUnknown(element, body);
        }

        bool isNotes = NotesBodyEmitter.IsNotesBody(element);
        if (isNotes)
        {
            input = NotesBodyEmitter.CutOverflow(input);
        }

        TextLayoutOptions options = SessionFonts.LayoutOptions(page.Options);
        TextLayout layout = page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, options, page.CancellationToken);
        Matrix3x2 transform = layout.FrameTransform * placement.RectangleTransform;
        Emit(element, new SceneText(element.Ref, body, layout, transform, GetLinks(body, layout)), IsStacked(input.Box.VerticalType), isNotes ? NotesBodyEmitter.GetClip(element, layout) : layout.Overflow.ClipRectangle);
    }

    /// <summary>Draws text that is laid out.</summary>
    /// <param name="element">The shape that shows the text.</param>
    /// <param name="text">The text and its place.</param>
    /// <param name="isStacked">Whether the characters stand one below the other.</param>
    /// <param name="clip">What is shown of the frame of the layout, or <see langword="null"/> for everything.</param>
    internal static void Emit(ElementContext element, SceneText text, bool isStacked, RectangleF? clip)
    {
        element.Page.Texts.Add(text);
        SceneLinkRecorder.AddText(element.Page, text);
        using BuilderScope scope = element.Builder.Transform(text.Transform);
        using BuilderScope clipping = TextClipEmitter.Push(element.Builder, clip);
        using var flow = new TextFlow(element, text);
        EmitLines(element, text.Layout, text.Layout.GetDecorations(), text.Transform, isStacked, flow);
    }

    /// <summary>Tells whether the characters of a text direction stand one below the other.</summary>
    internal static bool IsStacked(LayoutVerticalType vertical)
    {
        return vertical is LayoutVerticalType.WordArtVertical or LayoutVerticalType.WordArtVerticalRtl;
    }

    /// <summary>
    /// Draws the lines in their order. Per line that is: highlights, glyph runs in visual order after the bullet, underlines and strikethroughs. A run
    /// is drawn with its outline.
    /// </summary>
    private static void EmitLines(ElementContext element, TextLayout layout, IReadOnlyList<TextDecoration> decorations, Matrix3x2 toPage, bool isStacked, TextFlow flow)
    {
        int nextDecoration = 0;
        int nextRun = 0;
        int nextObject = 0;
        int nextBullet = 0;
        for (int line = 0; line < layout.Lines.Count; line++)
        {
            TextLineFrame frame = TextLineFrame.Of(element, layout, line, toPage) with { IsStacked = isStacked };
            flow.Enter(layout.Lines[line].ParagraphIndex);
            if (IsNext(TextDecorationKind.Highlight, line))
            {
                using EmissionScope highlights = flow.OpenHighlights();
                for (; IsNext(TextDecorationKind.Highlight, line); nextDecoration++)
                {
                    DecorationEmitter.Emit(decorations[nextDecoration], frame);
                }
            }

            for (; nextBullet < layout.Bullets.Count && layout.Bullets[nextBullet].LineIndex == line; nextBullet++)
            {
                EffectiveRunProperties? run = GetRun(layout.Bullets[nextBullet], frame);
                using EmissionScope label = flow.OpenLabel();
                using EmissionScope effects = TextEffectEmitter.Open(run is null ? null : TextEffectEmitter.Get(run), run?.Outline, frame);
                BulletEmitter.Emit(layout.Bullets[nextBullet], frame);
            }

            flow.BeginText();
            while (nextRun < layout.GlyphRuns.Count && layout.GlyphRuns[nextRun].LineIndex == line)
            {
                nextRun = EmitRuns(layout, nextRun, frame, flow);
            }

            for (; nextObject < layout.InlineObjects.Count && layout.InlineObjects[nextObject].LineIndex <= line; nextObject++)
            {
                flow.EmitObject(layout.InlineObjects[nextObject], frame);
            }

            for (; IsNext(TextDecorationKind.Underline, line) || IsNext(TextDecorationKind.Strikethrough, line); nextDecoration++)
            {
                TextDecoration decoration = decorations[nextDecoration];
                EffectiveRunProperties run = element.Page.TextInputs.Paints[decoration.StyleKey].Run;
                using EmissionScope effects = TextEffectEmitter.Open(TextEffectEmitter.Get(run), DecorationEmitter.GetOutline(decoration.Kind, run), frame);
                DecorationEmitter.Emit(decorations[nextDecoration], frame);
            }
        }

        bool IsNext(TextDecorationKind kind, int line)
        {
            return nextDecoration < decorations.Count && decorations[nextDecoration].LineIndex == line && decorations[nextDecoration].Kind == kind;
        }
    }

    /// <summary>Draws the runs of a line from an index on that have the same effects, which are one layer, and gets the index behind them.</summary>
    private static int EmitRuns(TextLayout layout, int start, in TextLineFrame line, TextFlow flow)
    {
        RunEffectGroup group = RunEffectGrouper.GetGroup(layout.GlyphRuns, start, line.Element.Page.TextInputs.Paints);
        using EmissionScope layer = TextEffectEmitter.Open(group.Effects, group.WidestOutline, line);
        for (int i = start; i < group.End; i++)
        {
            flow.EmitGlyphs(layout.GlyphRuns[i], line);
        }

        return group.End;
    }

    private static EffectiveRunProperties? GetRun(PositionedBullet bullet, in TextLineFrame line)
    {
        return bullet.GlyphRuns.Count > 0 ? line.Element.Page.TextInputs.Paints[bullet.GlyphRuns[0].Style.StyleKey].Run : null;
    }

    internal static List<TextLinkArea> GetLinks(TextBody body, TextLayout layout)
    {
        var links = new List<TextLinkArea>();
        int start = 0;
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            foreach (HyperlinkRange range in body.Paragraphs[i].GetHyperlinkRanges())
            {
                if (range.Click is { } click)
                {
                    IReadOnlyList<RectangleF> rectangles = layout.GetRangeRectangles(i, range.Range.Start - start, range.Range.Length);
                    if (rectangles.Count > 0)
                    {
                        links.Add(new TextLinkArea(click, rectangles));
                    }
                }
            }

            // Ranges count from the start of the body, where a line feed joins the paragraphs.
            start += body.Paragraphs[i].Items.Sum(static item => item.AgentLength) + 1;
        }

        return links;
    }
}
