// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Text;
using PowerSharp.Rendering.Text.Warp;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene.Warp;

/// <summary>Draws WordArt: text that the guide paths of a preset bend (FR-SCN-144, spec 24 section 6.6.5).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625. The warp works on the whole text rectangle; the insets, the anchor and the direction of the text have no
/// part in it. Two paths are the upper and the lower edge of a band: the ink of the text, with its bullets, highlights and underlines, is stretched to
/// fill it, also for <c>textPlain</c>. Four and six paths are two and three bands, on which the lines are dealt out from the top; all lines get the
/// scale of the band that is fullest, and lie in the middle of the height of theirs. Text on a single path keeps its size unless it is longer than
/// the path, and each glyph is turned as a whole; the path runs through the box of the line, not along the baseline. Fills and effects are
/// laid out in the box around the whole bent text, and the lengths of effects do not grow with the text.
/// </remarks>
internal static class TextWarpEngine
{
    /// <summary>Where a single path runs through the box of a line, from its top. Measured with eight fonts: 0.648 to 0.652.</summary>
    internal const float GuideInLine = 0.65f;

    /// <summary>Draws the text of a shape bent; <see langword="false"/> when it has to be drawn as plain text.</summary>
    internal static bool TryEmit(ElementContext element, TextBody body, TextLayoutInput input, in TextBoxPlacement placement, Text3DApproximator? threeD, Matrix3x2? projection)
    {
        PageBuildState page = element.Page;
        if (input.Box.Warp is not { } warp
            || !WarpPresets.TryEvaluate(warp.Preset, warp.Adjustments, placement.Size, out IReadOnlyList<Path> paths, page.Snapshot.Reporter, cancellationToken: page.CancellationToken)
            || paths.Count == 0)
        {
            return false;
        }

        TextLayoutInput plain = input with
        {
            Box = input.Box with
            {
                VerticalType = LayoutVerticalType.Horizontal,
                VerticalOverflow = LayoutVerticalOverflow.Overflow,
                HorizontalOverflow = LayoutHorizontalOverflow.Overflow,
            },
        };
        TextLayout layout = page.Request.Caches.TextLayouts.GetOrLayout(plain, page.Snapshot.Fonts, SessionFonts.LayoutOptions(page.Options), page.CancellationToken);

        // The body turns around the middle of the rectangle.
        var center = new Vector2(placement.Size.Width / 2, placement.Size.Height / 2);
        Matrix3x2 turn = layout.FrameTransform with { M31 = 0, M32 = 0 };
        Matrix3x2 toPage = Matrix3x2.CreateTranslation(-center) * turn * Matrix3x2.CreateTranslation(center) * placement.RectangleTransform;

        var markers = TextElementMarkers.Of(body, page.Options);
        List<Piece> pieces = GetPieces(layout, page.TextInputs.Paints, markers?.Units);
        var guides = new WarpGuide[paths.Count];
        for (int i = 0; i < guides.Length; i++)
        {
            guides[i] = WarpGuide.Create(paths[i]);
        }

        List<Piece> bent = guides.Length % 2 == 0 ? Stretch(pieces, guides, plain, layout) : Bend(pieces, guides, plain, layout);
        if (GetBounds(bent) is not { } box)
        {
            page.Texts.Add(new SceneText(element.Ref, body, layout, layout.FrameTransform * placement.RectangleTransform, layout.ContentBounds, TextBodyEmitter.GetLinks(body, layout)) { Projection = projection }.SeenIn(element));
            return true;
        }

        Matrix3x2 toBox = GetBoxTransform(layout.ContentBounds, box);
        var text = new SceneText(element.Ref, body, layout, toBox * toPage, layout.ContentBounds, TextBodyEmitter.GetLinks(body, layout));
        page.Texts.Add((text with { Projection = projection }).SeenIn(element));
        using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(element.Builder, PaintRole.Text);
        using BuilderScope scope = element.Builder.Transform(toPage);
        var frame = new TextLineFrame(element, toPage, box) { Baseline = box.Bottom, KeepsEffectLengths = true, ThreeD = threeD };

        // The lines of the layout stand for the bent ones, as for the metrics.
        var links = new TextLinkEmitter(page, text);
        if (markers?.Units is not null)
        {
            EmitUnits(bent, frame, markers, links, toBox);
            return true;
        }

        Emit(bent, frame, markers);
        InvisibleTextEmitter.Emit(element.Builder, bent, markers);
        if (!links.HasLinks)
        {
            return true;
        }

        using BuilderScope boxScope = element.Builder.Transform(toBox);
        for (int line = 0; line < layout.Lines.Count; line++)
        {
            links.Emit(line);
        }

        return true;
    }

    /// <summary>Reports a warp that is no preset (PS2412).</summary>
    internal static void ReportUnknown(ElementContext element, TextBody body)
    {
        if (body.GetEffective().Warp is { Preset: TextWarpPreset.Unknown })
        {
            element.Page.ReportOnce(DiagnosticDescriptors.WarpPresetUnknown, element.Ref, element.Ref);
        }
    }

    /// <summary>Gets the parts of a text in drawing order: highlights first, then line by line the bullet, glyphs and other decorations.</summary>
    internal static List<Piece> GetPieces(TextLayout layout, IReadOnlyList<TextPaintSource> paints, TextUnits? units)
    {
        var pieces = new List<Piece>();
        IReadOnlyList<TextDecoration> decorations = layout.GetDecorations();
        if (units is not null)
        {
            AddUnits(units);
            return pieces;
        }

        foreach (TextDecoration decoration in decorations)
        {
            if (decoration.Kind == TextDecorationKind.Highlight)
            {
                Add(new Piece(decoration.LineIndex, decoration.Outline, paints[decoration.StyleKey]) { Decoration = decoration });
            }
        }

        int nextBullet = 0;
        int nextRun = 0;
        int nextLine = 0;
        for (int line = 0; line < layout.Lines.Count; line++)
        {
            for (; nextBullet < layout.Bullets.Count && layout.Bullets[nextBullet].LineIndex <= line; nextBullet++)
            {
                // A picture cannot be bent; picture bullets are left out. They were not measured in PowerPoint.
                foreach (PositionedGlyphRun run in layout.Bullets[nextBullet].GlyphRuns)
                {
                    AddRun(run);
                }
            }

            for (; nextRun < layout.GlyphRuns.Count && layout.GlyphRuns[nextRun].LineIndex <= line; nextRun++)
            {
                AddRun(layout.GlyphRuns[nextRun]);
            }

            for (; nextLine < decorations.Count && decorations[nextLine].LineIndex <= line; nextLine++)
            {
                TextDecoration decoration = decorations[nextLine];
                if (decoration.Kind != TextDecorationKind.Highlight)
                {
                    Add(new Piece(decoration.LineIndex, decoration.Outline, paints[decoration.StyleKey]) { Decoration = decoration });
                }
            }
        }

        return pieces;

        void AddUnits(TextUnits units)
        {
            ILookup<int, PositionedBullet> bullets = layout.Bullets.ToLookup(static bullet => bullet.LineIndex);
            ILookup<int, PositionedGlyphRun> runs = layout.GlyphRuns.ToLookup(static run => run.LineIndex);
            ILookup<int, TextDecoration> parts = decorations.ToLookup(static decoration => decoration.LineIndex);
            for (int line = 0; line < layout.Lines.Count; line++)
            {
                foreach (PositionedGlyphRun run in bullets[line].SelectMany(static bullet => bullet.GlyphRuns))
                {
                    AddRun(run);
                }

                foreach (TextSegment segment in units.GetSegments(layout, line, runs[line], [], parts[line]))
                {
                    AddDecorations(segment, isHighlight: true);
                    foreach (PositionedGlyphRun run in segment.Glyphs)
                    {
                        AddRun(run, segment);
                    }

                    // Spaces of their own have no outline that could be bent; their place on the line is.
                    if (segment.Right > segment.Left && segment.Glyphs is [{ } space] && GlyphRunGeometry.GetOutline(space.Run).IsEmpty)
                    {
                        LayoutLine own = layout.Lines[line];
                        var box = RectangleF.FromEdges(segment.Left, own.BaselinePt - own.AscentPt, segment.Right, own.BaselinePt);
                        Add(new Piece(line, LinkRegionEmitter.GetPath([box]), paints[space.Style.StyleKey]) { Run = space, Segment = segment, Blank = box });
                    }

                    AddDecorations(segment, isHighlight: false);
                }
            }
        }

        void AddDecorations(TextSegment segment, bool isHighlight)
        {
            foreach (TextDecoration decoration in segment.Decorations.Where(decoration => decoration.Kind == TextDecorationKind.Highlight == isHighlight))
            {
                Add(new Piece(decoration.LineIndex, decoration.Outline, paints[decoration.StyleKey]) { Decoration = decoration, Segment = segment });
            }
        }

        void AddRun(PositionedGlyphRun run, TextSegment? segment = null)
        {
            Add(new Piece(run.LineIndex, Text3DApproximator.GetOutline(run), paints[run.Style.StyleKey]) { Run = run, Segment = segment });
        }

        void Add(Piece piece)
        {
            if (!piece.Outline.IsEmpty)
            {
                pieces.Add(piece with { Order = pieces.Count });
            }
        }
    }

    /// <summary>Stretches the lines into the bands between pairs of paths. PowerPoint also counts the spaces at the ends of lines.</summary>
    private static List<Piece> Stretch(List<Piece> pieces, WarpGuide[] guides, TextLayoutInput input, TextLayout layout)
    {
        // The highest band and the one that is the fullest give the scale.
        var bent = new List<Piece>(pieces.Count);
        var bands = new (List<Piece> Pieces, RectangleF Ink, double Length)[guides.Length / 2];
        float height = 0;
        double scale = double.PositiveInfinity;
        for (int band = 0; band < bands.Length; band++)
        {
            (int first, int end) = GetLines(layout.Lines.Count, bands.Length, band);
            List<Piece> own = pieces.FindAll(piece => piece.Line >= first && piece.Line < end);
            RectangleF ink = GetBounds(own) ?? default;
            double length = (guides[2 * band].Length + guides[(2 * band) + 1].Length) / 2;
            bands[band] = (own, ink, length);
            height = Math.Max(height, ink.Height);
            scale = ink.Width > 0 ? Math.Min(scale, length / ink.Width) : scale;
        }

        if (!(height > 0) || !double.IsFinite(scale))
        {
            return bent;
        }

        LayoutAlignment alignment = GetAlignment(input.Paragraphs[0].Style);
        for (int band = 0; band < bands.Length; band++)
        {
            (List<Piece> own, RectangleF ink, double length) = bands[band];
            WarpGuide top = guides[2 * band];
            WarpGuide bottom = guides[(2 * band) + 1];
            float start = ink.Top - ((height - ink.Height) / 2);
            double share = length > 0 ? scale / length : 0;
            double before = alignment switch
            {
                LayoutAlignment.Center => (1 - (ink.Width * share)) / 2,
                LayoutAlignment.Right => 1 - (ink.Width * share),
                _ => 0,
            };
            foreach (Piece piece in own)
            {
                bent.Add(Map(piece, point =>
                {
                    double u = before + ((point.X - ink.Left) * share);
                    return Vector2.Lerp(top.GetAt(u * top.Length).Point, bottom.GetAt(u * bottom.Length).Point, (point.Y - start) / height);
                }));
            }
        }

        // Highlights are below all text, as they were.
        bent = [.. bent.OrderBy(static piece => piece.Order)];
        return bent;
    }

    /// <summary>Lets the lines follow single paths.</summary>
    private static List<Piece> Bend(List<Piece> pieces, WarpGuide[] guides, TextLayoutInput input, TextLayout layout)
    {
        string preset = input.Box.Warp!.Preset;
        var bent = new List<Piece>(pieces.Count);
        var places = new LinePlace[layout.Lines.Count];
        float scale = 1;
        for (int i = 0; i < guides.Length; i++)
        {
            (int first, int end) = GetLines(places.Length, guides.Length, i);
            if (first == end)
            {
                continue;
            }

            float level = GetPosition(preset, i) switch
            {
                GuidePosition.Middle when end - first > 1 => (layout.Lines[first].Bounds.Top + layout.Lines[end - 1].Bounds.Bottom) / 2,
                GuidePosition.Below => GetLevel(layout.Lines[first]),
                _ => GetLevel(layout.Lines[end - 1]),
            };
            for (int line = first; line < end; line++)
            {
                (float left, float right) = GetExtent(layout, line);
                float height = level - GetLevel(layout.Lines[line]);
                places[line] = new LinePlace(guides[i], level, height, left, right, GetAlignment(input.Paragraphs[layout.Lines[line].ParagraphIndex].Style));
                double length = guides[i].Offset(height).Length;
                if (right - left > length && length > 0)
                {
                    scale = Math.Min(scale, (float)(length / (right - left)));
                }
            }
        }

        foreach (Piece piece in pieces)
        {
            LinePlace place = places[piece.Line];
            WarpGuide guide = place.Guide.Offset(place.Height * scale);
            double width = (place.Right - place.Left) * scale;
            double start = place.Alignment switch
            {
                LayoutAlignment.Center => (guide.Length - width) / 2,
                LayoutAlignment.Right => guide.Length - width,
                _ => 0,
            };
            float lineLevel = place.Level - place.Height;
            if (piece is { Run: { } run, Blank: null })
            {
                bent.Add(BendGlyphs(piece, run.Run, x => guide.GetAt(start + ((x - place.Left) * scale)), lineLevel, scale));
            }
            else
            {
                // Before the middle of the first glyph and behind that of the last one a line goes on straight, as these glyphs do.
                (float from, float to) = GetMiddles(layout, piece.Line);
                bent.Add(Map(piece, point =>
                {
                    float x = Math.Clamp(point.X, from, to);
                    (Vector2 at, Vector2 tangent) = guide.GetAt(start + ((x - place.Left) * scale));
                    return at + ((point.X - x) * scale * tangent) + ((lineLevel - point.Y) * scale * WarpGuide.GetUp(tangent));
                }));
            }
        }

        return bent;
    }

    /// <summary>Turns each glyph as a whole around the middle of its advance.</summary>
    private static Piece BendGlyphs(Piece piece, GlyphRun run, Func<double, (Vector2 Point, Vector2 Tangent)> getAt, float level, float scale)
    {
        Matrix3x2[] places = GlyphRunGeometry.GetGlyphTransforms(run);
        var builder = new PathBuilder();
        for (int i = 0; i < places.Length; i++)
        {
            Path glyph = run.Face.GetOutline(run.GetGlyphId(i));
            if (glyph.IsEmpty)
            {
                continue;
            }

            if (run.SyntheticStyle.IsBold)
            {
                glyph = SyntheticStyle.EmboldenOutline(glyph, run.SyntheticStyle.BoldWidth);
            }

            float middle = GetMiddle(run, i);
            (Vector2 at, Vector2 tangent) = getAt(middle);
            Matrix3x2 turn = Matrix3x2.CreateTranslation(-middle, -level)
                * Matrix3x2.CreateScale(scale)
                * new Matrix3x2(tangent.X, tangent.Y, -tangent.Y, tangent.X, at.X, at.Y);
            Append(builder, PathTransform.Transform(glyph, places[i] * turn));
        }

        return piece with { Outline = builder.ToPath() };
    }

    private static float GetLevel(LayoutLine line)
    {
        return line.Bounds.Top + (line.Bounds.Height * GuideInLine);
    }

    private static float GetMiddle(GlyphRun run, int glyph)
    {
        return run.GetGlyphOrigin(glyph).X - run.Positions.GetOffset(glyph).X + (run.Positions.GetAdvance(glyph) / 2);
    }

    /// <summary>Gets the middles of the leftmost and the rightmost glyph of a line.</summary>
    private static (float From, float To) GetMiddles(TextLayout layout, int line)
    {
        float from = float.PositiveInfinity;
        float to = float.NegativeInfinity;
        foreach (PositionedGlyphRun run in layout.GlyphRuns)
        {
            for (int i = 0; run.LineIndex == line && i < run.Run.GlyphCount; i++)
            {
                from = Math.Min(from, GetMiddle(run.Run, i));
                to = Math.Max(to, GetMiddle(run.Run, i));
            }
        }

        return from <= to ? (from, to) : (layout.Lines[line].Bounds.Left, layout.Lines[line].Bounds.Right);
    }

    private static void Append(PathBuilder target, Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    _ = target.MoveTo(points[next++]);
                    break;
                case PathVerb.LineTo:
                    _ = target.LineTo(points[next++]);
                    break;
                case PathVerb.QuadTo:
                    _ = target.QuadTo(points[next], points[next + 1]);
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    _ = target.CubicTo(points[next], points[next + 1], points[next + 2]);
                    next += 3;
                    break;
                default:
                    _ = target.Close();
                    break;
            }
        }
    }

    /// <summary>Draws the runs, words or letters one after the other, each in its marker with its outlines, invisible glyphs and links.</summary>
    private static void EmitUnits(List<Piece> pieces, in TextLineFrame frame, TextElementMarkers markers, TextLinkEmitter links, in Matrix3x2 toBox)
    {
        DisplayListBuilder builder = frame.Element.Builder;
        for (int next = 0; next < pieces.Count;)
        {
            int paragraph = pieces[next].Paragraph;
            using BuilderScope around = builder.Element(markers.GetParagraph(paragraph));
            using var scope = new TextUnitScope(builder, markers, paragraph);
            while (next < pieces.Count && pieces[next].Paragraph == paragraph)
            {
                TextSegment? segment = pieces[next].Segment;
                int end = pieces.FindIndex(next, piece => !ReferenceEquals(piece.Segment, segment));
                end = end < 0 ? pieces.Count : end;
                List<Piece> own = pieces.GetRange(next, end - next);
                if (segment is not null)
                {
                    scope.Enter(segment.Unit);
                }

                if (own.Exists(static piece => piece.Blank is null))
                {
                    Emit(own, frame, null);
                }

                InvisibleTextEmitter.Emit(builder, own, null);
                if (segment is not null && links.HasLinks)
                {
                    using BuilderScope box = builder.Transform(toBox);
                    links.Emit(segment);
                }

                next = end;
            }
        }
    }

    private static void Emit(List<Piece> pieces, in TextLineFrame frame, TextElementMarkers? markers)
    {
        if (frame.ThreeD is { } threeD)
        {
            TextLineFrame whole = frame;
            threeD.Draw(pieces, _ => whole, markers);
            return;
        }

        int next = 0;
        while (next < pieces.Count)
        {
            EffectProperties? effects = GetEffects(pieces[next]);
            LineProperties? widest = null;
            int end = next;
            for (; end < pieces.Count && (end == next || Equals(GetEffects(pieces[end]), effects)); end++)
            {
                widest = RunEffectGrouper.GetWider(widest, GetOutline(pieces[end]));
            }

            using EmissionScope layer = TextEffectEmitter.Open(effects, widest, frame);
            for (; next < end; next++)
            {
                Piece piece = pieces[next];
                if (piece.Blank is not null)
                {
                    continue;
                }

                using var marker = EmissionScope.Open(frame.Element.Builder);
                if (markers is not null)
                {
                    frame.Element.Builder.BeginElement(markers.GetParagraph(piece.Paragraph));
                }

                if (piece.Decoration is { } decoration)
                {
                    DecorationEmitter.Emit(decoration, piece.Outline, frame);
                }
                else
                {
                    DecorationEmitter.Draw(piece.Outline, isHairline: false, RunPaintMapper.GetFill(piece.Source), piece.Source.Run.Outline, frame);
                }
            }
        }
    }

    private static EffectProperties? GetEffects(Piece piece)
    {
        return piece.Decoration?.Kind == TextDecorationKind.Highlight ? null : TextEffectEmitter.Get(piece.Source.Run);
    }

    private static LineProperties? GetOutline(Piece piece)
    {
        return piece.Decoration is not { } decoration ? piece.Source.Run.Outline
            : decoration.Kind == TextDecorationKind.Highlight ? null
            : DecorationEmitter.GetOutline(decoration.Kind, piece.Source.Run);
    }

    private static Piece Map(Piece piece, Func<Vector2, Vector2> map)
    {
        var builder = new PathBuilder();
        WarpMapping.Append(builder, piece.Outline, map);
        return piece with { Outline = builder.ToPath() };
    }

    /// <summary>Deals lines out: the upper paths get one more when they do not divide evenly.</summary>
    internal static (int First, int End) GetLines(int lines, int groups, int group)
    {
        int each = lines / groups;
        int more = lines % groups;
        int first = (group * each) + Math.Min(group, more);
        return (first, first + each + (group < more ? 1 : 0));
    }

    /// <summary>Gets where the lines stand that share a path. Measured: above it on an upper arc, below it on a lower one, around it on a line.</summary>
    private static GuidePosition GetPosition(string preset, int guide)
    {
        return preset switch
        {
            "textArchDown" => GuidePosition.Below,
            "textButton" => guide switch
            {
                0 => GuidePosition.Above,
                1 => GuidePosition.Middle,
                _ => GuidePosition.Below,
            },
            _ => GuidePosition.Above,
        };
    }

    private static (float Left, float Right) GetExtent(TextLayout layout, int line)
    {
        RectangleF bounds = layout.Lines[line].Bounds;
        (float left, float right) = (bounds.Left, bounds.Right);
        foreach (PositionedBullet bullet in layout.Bullets)
        {
            if (bullet.LineIndex == line)
            {
                left = Math.Min(left, bullet.Bounds.Left);
                right = Math.Max(right, bullet.Bounds.Right);
            }
        }

        return (left, right);
    }


    private static LayoutAlignment GetAlignment(LayoutParagraphStyle style)
    {
        return style.Alignment;
    }

    private static Matrix3x2 GetBoxTransform(RectangleF from, RectangleF to)
    {
        float x = from.Width > 0 ? to.Width / from.Width : 1;
        float y = from.Height > 0 ? to.Height / from.Height : 1;
        return new Matrix3x2(x, 0, 0, y, to.X - (from.X * x), to.Y - (from.Y * y));
    }

    private static RectangleF? GetBounds(List<Piece> pieces)
    {
        RectangleF? bounds = null;
        foreach (Piece piece in pieces)
        {
            if (piece.Blank is null)
            {
                bounds = bounds is { } before ? Unite(before, piece.Outline.Bounds) : piece.Outline.Bounds;
            }
        }

        return bounds;
    }

    private static RectangleF Unite(RectangleF first, RectangleF second)
    {
        return RectangleF.FromEdges(
            Math.Min(first.Left, second.Left),
            Math.Min(first.Top, second.Top),
            Math.Max(first.Right, second.Right),
            Math.Max(first.Bottom, second.Bottom));
    }

    private enum GuidePosition
    {
        Above,
        Middle,
        Below,
    }

    private readonly record struct LinePlace(WarpGuide Guide, float Level, float Height, float Left, float Right, LayoutAlignment Alignment);
}

/// <summary>A part of a text whose outline is painted in one go: bent text and text in 3D.</summary>
/// <param name="Line">The index of its line.</param>
/// <param name="Outline">Its outline.</param>
/// <param name="Source">Its formatting.</param>
internal sealed record Piece(int Line, Path Outline, TextPaintSource Source)
{
    /// <summary>Gets the glyphs, or <see langword="null"/>.</summary>
    internal PositionedGlyphRun? Run { get; init; }

    /// <summary>Gets the decoration, or <see langword="null"/>.</summary>
    internal TextDecoration? Decoration { get; init; }

    /// <summary>Gets the run, word or letter that it is a part of, when these are marked.</summary>
    internal TextSegment? Segment { get; init; }

    /// <summary>Gets the place on the line of spaces, whose outline is this box and is not painted.</summary>
    internal RectangleF? Blank { get; init; }

    /// <summary>Gets the index of its paragraph.</summary>
    internal int Paragraph => Run?.ParagraphIndex ?? Decoration?.ParagraphIndex ?? 0;

    /// <summary>Gets where it is drawn: highlights first, then line by line glyphs before decorations.</summary>
    internal int Order { get; init; }
}
