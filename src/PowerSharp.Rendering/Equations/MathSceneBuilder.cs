// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Equations;

/// <summary>One thing that a laid-out equation draws: a glyph run, or a filled path for a rule or a synthesized shape.</summary>
/// <param name="Glyphs">The glyph run, or <see langword="null"/>.</param>
/// <param name="Path">The path, or <see langword="null"/>.</param>
/// <param name="Format">The formatting that the content declares, or <see langword="null"/> for that of the text around the equation.</param>
internal readonly record struct MathDrawing(GlyphRun? Glyphs, GraphicsPath? Path, RunProperties? Format);

/// <summary>What the drawing of an equation needs besides its layout.</summary>
/// <param name="Box">The laid-out equation.</param>
/// <param name="Line">The line of text it stands in, in the space of the equation: the origin is the left end of its baseline.</param>
/// <param name="Placement">The equation in the text layout.</param>
/// <param name="Style">The style of the text around the equation.</param>
/// <param name="Resolve">Gets the effective formatting of declared formatting.</param>
internal sealed record MathSceneInput(MathLayoutBox Box, TextLineFrame Line, PositionedInlineObject Placement, LayoutRunStyle Style, Func<RunProperties?, TextPaintSource> Resolve);

/// <summary>
/// Turns the boxes of a laid-out equation into drawing commands (chapter 19 section 7.2, FR-MTH-210, RR-MTH-001 to RR-MTH-006; T19.17.01): glyph runs in the
/// math font, filled rectangles for rules and filled paths for synthesized shapes, each with the fill and outline of its formatting.
/// </summary>
internal static class MathSceneBuilder
{
    // Glyphs whose baselines differ by less than this are on one line, in points.
    private const float SameLine = 0.0005f;

    /// <summary>Lists what an equation draws, in drawing order. Neighboring glyphs of one math run, font, size and baseline form one glyph run.</summary>
    /// <param name="box">The laid-out equation.</param>
    /// <returns>The drawings in points, from the origin of the box, with the y axis down.</returns>
    public static List<MathDrawing> GetDrawings(MathLayoutBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
        var drawings = new List<MathDrawing>();
        var pending = new PendingRun();
        Collect(box, 0, 0, pending, drawings);
        pending.Flush(drawings);
        return drawings;
    }

    /// <summary>Draws an equation. The space of the builder is that of the equation.</summary>
    /// <param name="input">The equation.</param>
    public static void Draw(MathSceneInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        TextLineFrame line = input.Line;
        DisplayListBuilder builder = line.Element.Builder;
        RunProperties? format = null;
        TextPaintSource source = input.Resolve(null);
        foreach (MathDrawing drawing in GetDrawings(input.Box))
        {
            if (!ReferenceEquals(drawing.Format, format))
            {
                format = drawing.Format;
                source = input.Resolve(format);
            }

            if (drawing.Glyphs is { } glyphs)
            {
                GlyphRunEmitter.Emit(new PositionedGlyphRun(glyphs, input.Placement.ParagraphIndex, input.Placement.LineIndex, 0, 1, input.Style), source, line);
                continue;
            }

            PathId path = builder.AddPath(drawing.Path!);
            if (RunPaintMapper.Add(RunPaintMapper.GetFill(source), line) is { } paint)
            {
                builder.FillPath(path, paint);
            }

            if (RunPaintMapper.AddOutline(source.Run.Outline, line) is { } outline)
            {
                StrokeEmitter.Draw(builder, drawing.Path!, outline.Style, outline.Line, outline.Paint, FillRule.NonZero);
            }
        }
    }

    // The nesting limit of the model bounds the depth of the boxes.
    private static void Collect(MathLayoutBox box, float x, float y, PendingRun pending, List<MathDrawing> drawings)
    {
        switch (box.Content)
        {
            case MathGlyphContent glyphs:
                pending.Add(glyphs, x, y, drawings);
                break;
            case MathRuleContent rule when box.Width > 0 && box.Height > 0:
                pending.Flush(drawings);
                drawings.Add(new MathDrawing(null, Rectangle(x, y - box.Ascent, x + box.Width, y + box.Descent), rule.Format));
                break;
            case MathShapeContent shape:
                pending.Flush(drawings);
                drawings.Add(new MathDrawing(null, PathTransform.Transform(shape.Shape.Path, Matrix3x2.CreateTranslation(x, y)), shape.Format));
                break;
        }

        foreach (MathPositionedBox child in box.Children)
        {
            Collect(child.Box, x + child.X, y + child.Y, pending, drawings);
        }
    }

    private static GraphicsPath Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    /// <summary>Glyphs that may still be joined by the next ones.</summary>
    private sealed class PendingRun
    {
        private readonly List<(uint Glyph, float X, float Y, int Cluster)> _glyphs = [];
        private readonly StringBuilder _text = new();
        private FontFace? _face;
        private float _size;
        private RunProperties? _format;

        public void Add(MathGlyphContent content, float x, float y, List<MathDrawing> drawings)
        {
            // The parts of a stretched glyph all stand for one character, so they do not mix with letters.
            bool isAssembly = content.Glyphs.Count > 1 && content.Glyphs[^1].Cluster == content.Glyphs[0].Cluster && content.Glyphs[^1].Y != content.Glyphs[0].Y;
            if (isAssembly)
            {
                Flush(drawings);
            }

            int start = _text.Length;
            bool isAppended = false;
            foreach (MathPlacedGlyph glyph in content.Glyphs)
            {
                float glyphX = x + glyph.X;
                float glyphY = y + glyph.Y;
                if (_glyphs.Count > 0 && !(ReferenceEquals(glyph.Face, _face) && glyph.FontSize == _size && ReferenceEquals(content.Format, _format)
                    && glyphX >= _glyphs[^1].X && (isAssembly || Math.Abs(glyphY - _glyphs[0].Y) < SameLine)))
                {
                    Flush(drawings);
                    isAppended = false;
                }

                if (!isAppended)
                {
                    start = _text.Length;
                    _text.Append(content.Text);
                    isAppended = true;
                }

                _face = glyph.Face;
                _size = glyph.FontSize;
                _format = content.Format;
                _glyphs.Add((glyph.GlyphId, glyphX, glyphY, start + glyph.Cluster));
            }

            if (isAssembly)
            {
                Flush(drawings);
            }
        }

        public void Flush(List<MathDrawing> drawings)
        {
            int count = _glyphs.Count;
            if (count == 0)
            {
                _text.Clear();
                return;
            }

            uint[] ids = new uint[count];
            float[] advances = new float[count];
            var offsets = new PointF[count];
            var clusters = new GlyphCluster[count];
            (_, float originX, float originY, _) = _glyphs[0];
            for (int i = 0; i < count; i++)
            {
                (uint id, float x, float y, int cluster) = _glyphs[i];
                ids[i] = id;
                advances[i] = i + 1 < count ? _glyphs[i + 1].X - x : _face!.GetGlyphMetrics((ushort)id).Advance * _size / _face.UnitsPerEm;
                offsets[i] = new PointF(0, y - originY);
                int next = i + 1;
                while (next < count && _glyphs[next].Cluster <= cluster)
                {
                    next++;
                }

                clusters[i] = new GlyphCluster(cluster, (next < count ? _glyphs[next].Cluster : _text.Length) - cluster);

                // The parts of an assembly share one cluster: looking for the next one from every part would take quadratic time.
                for (int k = i + 1; k < next; k++)
                {
                    (uint partId, float partX, float partY, _) = _glyphs[k];
                    ids[k] = partId;
                    advances[k] = k + 1 < count ? _glyphs[k + 1].X - partX : _face!.GetGlyphMetrics((ushort)partId).Advance * _size / _face.UnitsPerEm;
                    offsets[k] = new PointF(0, partY - originY);
                    clusters[k] = clusters[i];
                }

                i = next - 1;
            }

            var run = GlyphRun.Create(_face!, _size, ids, GlyphPositions.Create(advances, offsets), new PointF(originX, originY), GlyphOrientation.Horizontal, 0, null, _text.ToString(), clusters);
            drawings.Add(new MathDrawing(run, null, _format));
            _glyphs.Clear();
            _text.Clear();
        }
    }
}
