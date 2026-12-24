// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws a line run by run, word by word or letter by letter in visual order (FR-SCN-502, FR-SCN-503): each with its highlight, glyphs, underline, strikethrough
/// and links in its marker.
/// </summary>
internal static class TextUnitEmitter
{
    internal static void Emit(IReadOnlyList<TextSegment> segments, in TextLineFrame line, TextElementMarkers? markers, int paragraph, TextLinkEmitter links)
    {
        PageBuildState page = line.Element.Page;
        DisplayListBuilder builder = page.Builder;
        using var scope = new TextUnitScope(builder, markers, paragraph);
        foreach (TextSegment segment in segments)
        {
            // Spaces at the end of a line draw nothing.
            if (segment is { Glyphs.Count: 0, Objects.Count: 0, Decorations.Count: 0 })
            {
                continue;
            }

            scope.Enter(segment.Unit);
            line.ThreeD?.Draw(segment.Glyphs, segment.Decorations, line);
            foreach (TextDecoration decoration in segment.Decorations)
            {
                if (decoration.Kind == TextDecorationKind.Highlight)
                {
                    DecorationEmitter.Emit(decoration, line);
                }
            }

            for (int next = 0; next < segment.Glyphs.Count;)
            {
                RunEffectGroup group = RunEffectGrouper.GetGroup(segment.Glyphs, next, page.TextInputs.Paints);
                using EmissionScope layer = TextEffectEmitter.Open(group.Effects, group.WidestOutline, line);
                for (; next < group.End; next++)
                {
                    GlyphRunEmitter.Emit(segment.Glyphs[next], line);
                }
            }

            foreach (PositionedInlineObject placed in segment.Objects)
            {
                InlineMathEmitter.Emit(placed, line);
            }

            foreach (TextDecoration decoration in segment.Decorations)
            {
                if (decoration.Kind != TextDecorationKind.Highlight)
                {
                    EffectiveRunProperties run = page.TextInputs.Paints[decoration.StyleKey].Run;
                    using EmissionScope effects = TextEffectEmitter.Open(TextEffectEmitter.Get(run), DecorationEmitter.GetOutline(decoration.Kind, run), line);
                    DecorationEmitter.Emit(decoration, line);
                }
            }

            links.Emit(segment);
        }
    }
}
