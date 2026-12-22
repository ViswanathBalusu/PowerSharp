// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// Draws a run as a raster island with text that is not painted over it (spec 27 FR-PDF-195, FR-PDF-205): runs whose font may not be embedded, with the
/// text in another font, and runs with a synthetic style when the options ask for pixels.
/// </summary>
/// <param name="islands">The writer of the islands.</param>
/// <param name="text">The text of the document.</param>
/// <param name="dpi">The resolution per inch of the page.</param>
internal sealed class RestrictedRunRasterizer(RasterIslandWriter islands, PdfTextWriter text, float dpi) : IRestrictedRunRasterizer
{
    /// <inheritdoc />
    public void Write(PdfContentWriter content, PdfResourceScope resources, GlyphRun run, in GlyphRunPaints paints, FontEmbeddingDecision decision, SyntheticStyle style)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(decision);
        Path outline = GlyphRunGeometry.GetOutline(run, style);
        if (!outline.IsEmpty)
        {
            Draw(content, resources, run, paints, PathBounds.Compute(outline));
        }

        GlyphRun shown = decision.InvisibleTextFace is { } face ? Substitute(run, face) : run;
        if (shown.GlyphCount > 0)
        {
            text.WriteInvisible(content, shown, resources);
        }
    }

    /// <summary>Gets a run with the text and the positions of another run in another face, for text that is not painted.</summary>
    /// <param name="run">The run.</param>
    /// <param name="face">The face.</param>
    /// <returns>A run with one glyph for each cluster, the space where the face has no character for it; without glyphs when the face has no space either.</returns>
    public static GlyphRun Substitute(GlyphRun run, IFontFaceRef face)
    {
        FontFace opened = face as FontFace ?? FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex })[0];
        _ = opened.TryGetGlyph(' ', out ushort space);
        var glyphs = new List<uint>();
        var offsets = new List<PointF>();
        var clusters = new List<GlyphCluster>();
        for (int i = 0; i < run.GlyphCount; i++)
        {
            GlyphCluster cluster = run.GetCluster(i);
            if (cluster.Length == 0 || (i > 0 && run.GetCluster(i - 1) == cluster))
            {
                continue;
            }

            var first = Rune.GetRuneAt(UnmappedGlyphPolicy.Clean(run.SourceText.AsSpan(cluster.Start, cluster.Length)), 0);
            if (!opened.TryGetGlyph(first.Value, out ushort glyph) || glyph == 0)
            {
                glyph = space;
            }

            if (glyph == 0)
            {
                continue;
            }

            PointF origin = run.GetGlyphOrigin(i);
            // A space that stands for another character comes twice: glyphs that share a cluster keep the text that they have elsewhere.
            for (int copies = glyph == space && first.Value != ' ' ? 2 : 1; copies > 0; copies--)
            {
                glyphs.Add(glyph);
                offsets.Add(new PointF(origin.X - run.Origin.X, origin.Y - run.Origin.Y));
                clusters.Add(cluster);
            }
        }

        return GlyphRun.Create(
            face,
            run.EmSize,
            [.. glyphs],
            GlyphPositions.Create(new float[glyphs.Count], [.. offsets]),
            run.Origin,
            GlyphOrientation.Horizontal,
            run.BidiLevel,
            run.Language,
            run.SourceText,
            [.. clusters]);
    }

    // The run is drawn alone on a page of its own, at the size that it has on the page of the document.
    private void Draw(PdfContentWriter content, PdfResourceScope resources, GlyphRun run, in GlyphRunPaints paints, RectangleF bounds)
    {
        PdfMatrix current = content.CurrentTransform;
        double determinant = Math.Abs((current.A * current.D) - (current.B * current.C));
        float scale = (float)Math.Sqrt(determinant);
        if (!(scale > 0f && float.IsFinite(scale)))
        {
            return;
        }

        float reach = paints.Stroke is { } line ? line.Width * (line.Join == StrokeJoin.Miter ? Math.Max(line.MiterLimit, 1f) : 1f) / 2f : 0f;
        float margin = reach + (2f * 72f / dpi / scale);
        var box = new RectangleF(bounds.X - margin, bounds.Y - margin, bounds.Width + (2f * margin), bounds.Height + (2f * margin));
        Matrix3x2 toIsland = Matrix3x2.CreateTranslation(-box.X, -box.Y) * Matrix3x2.CreateScale(scale);
        var size = new SizeF(box.Width * scale, box.Height * scale);
        var builder = new DisplayListBuilder(size);
        using (builder.Transform(toIsland))
        {
            PaintId? fill = paints.Fill is { } color ? builder.AddPaint(new SolidPaint(color)) : null;
            GlyphRunId id = builder.AddGlyphRun(run);
            if (paints.Stroke is { } stroke)
            {
                builder.DrawGlyphRun(id, fill, builder.AddStroke(stroke), builder.AddPaint(new SolidPaint(paints.StrokeColor)));
            }
            else
            {
                builder.DrawGlyphRun(id, fill);
            }
        }

        DisplayList page = builder.Build();
        if (page.CommandCount == 0 || !Matrix3x2.Invert(toIsland, out Matrix3x2 toLocal))
        {
            return;
        }

        var request = IslandRequest.ForCommandRange(page, 0, page.CommandCount, new RectangleF(0f, 0f, size.Width, size.Height), dpi, IslandBackground.Transparent);
        if (!islands.TryDrawRequest(content, request, toLocal, resources, CancellationToken.None))
        {
            throw new NotSupportedException("A run that is drawn as pixels is nested deeper than the q limit of the profile allows (FR-PDF-066).");
        }
    }
}
