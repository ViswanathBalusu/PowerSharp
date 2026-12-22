// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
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
        var options = new TextLayoutOptions { DisableLigatures = page.Options.DisableLigatures };
        TextLayout layout = page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, options, page.CancellationToken);
        Matrix3x2 transform = layout.FrameTransform * placement.RectangleTransform;
        page.Texts.Add(new SceneText(element.Ref, body, layout, transform, GetLinks(body, layout)));
        using BuilderScope scope = element.Builder.Transform(transform);
        using BuilderScope clip = TextClipEmitter.Push(element.Builder, layout);
        bool isStacked = input.Box.VerticalType is LayoutVerticalType.WordArtVertical or LayoutVerticalType.WordArtVerticalRtl;
        EmitLines(element, layout, layout.GetDecorations(), transform, isStacked);
    }

    /// <summary>
    /// Draws the lines in their order. Per line that is: highlights, glyph runs in visual order after the bullet, underlines and strikethroughs. A run
    /// is drawn with its outline.
    /// </summary>
    private static void EmitLines(ElementContext element, TextLayout layout, IReadOnlyList<TextDecoration> decorations, Matrix3x2 toPage, bool isStacked)
    {
        int nextDecoration = 0;
        int nextRun = 0;
        int nextBullet = 0;
        for (int line = 0; line < layout.Lines.Count; line++)
        {
            TextLineFrame frame = TextLineFrame.Of(element, layout, line, toPage) with { IsStacked = isStacked };
            for (; IsNext(TextDecorationKind.Highlight, line); nextDecoration++)
            {
                DecorationEmitter.Emit(decorations[nextDecoration], frame);
            }

            for (; nextBullet < layout.Bullets.Count && layout.Bullets[nextBullet].LineIndex == line; nextBullet++)
            {
                BulletEmitter.Emit(layout.Bullets[nextBullet], frame);
            }

            for (; nextRun < layout.GlyphRuns.Count && layout.GlyphRuns[nextRun].LineIndex == line; nextRun++)
            {
                GlyphRunEmitter.Emit(layout.GlyphRuns[nextRun], frame);
            }

            for (; IsNext(TextDecorationKind.Underline, line) || IsNext(TextDecorationKind.Strikethrough, line); nextDecoration++)
            {
                DecorationEmitter.Emit(decorations[nextDecoration], frame);
            }
        }

        bool IsNext(TextDecorationKind kind, int line)
        {
            return nextDecoration < decorations.Count && decorations[nextDecoration].LineIndex == line && decorations[nextDecoration].Kind == kind;
        }
    }

    private static List<TextLinkArea> GetLinks(TextBody body, TextLayout layout)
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
