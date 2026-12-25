// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Picture;

/// <summary>
/// Turns text marks into glyph runs (spec 31 RR-IMP-006). Every run is horizontal: the places of the glyphs say where vertical text goes. The modes that clip draw
/// like those that do not.
/// </summary>
/// <param name="writer">The writer of the marks around the text.</param>
/// <param name="builder">The builder.</param>
/// <param name="toList">The matrix from page space to the list.</param>
/// <param name="area">The part of the list that can be seen.</param>
internal sealed class GlyphRunAdapter(MarkWriter writer, DisplayListBuilder builder, PdfMatrix toList, PdfRectangle area)
{
    private const double IdentityTolerance = 1e-5;
    private const double MaxSize = 1e6;
    private const float SyntheticBoldWidth = 1f / 24;
    private const float SyntheticObliqueAngle = 0.2443461f;

    /// <summary>Writes a mark that is not of a Type 3 font.</summary>
    /// <param name="mark">The mark.</param>
    public void Write(TextMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        PdfMatrix em = mark.Matrix * toList with { E = 0, F = 0 };
        double size = Math.Abs(em.Determinant) / DeterministicMath.Hypot(em.A, em.B);
        if (!(size is > 0 and <= MaxSize))
        {
            return;
        }

        // Runs have y down, so upright text on an upright page needs no transform.
        PdfMatrix run = new PdfMatrix(1 / size, 0, 0, -1 / size, 0, 0) * em;
        bool isPlain = Math.Abs(run.A - 1) + Math.Abs(run.B) + Math.Abs(run.C) + Math.Abs(run.D - 1) < IdentityTolerance;
        run = isPlain ? PdfMatrix.Identity : run;
        if (!run.TryInvert(out PdfMatrix toRun) || Create(mark, size, toList * toRun) is not { } glyphs)
        {
            return;
        }

        GlyphRunId id = builder.AddGlyphRun(glyphs);
        (double layerAlpha, double fillAlpha, double strokeAlpha) = writer.GetOpacities(mark, mark.Fill is not null, mark.Stroke);
        bool layer = writer.OpenLayer(mark, layerAlpha, isIsolated: true);
        System.Numerics.Matrix3x2 transform = MarkWriter.ToMatrix(run);
        if (mark.Fill is { } fill)
        {
            writer.PaintShape(fill, fillAlpha, toRun, area, (target, paint) => Draw(target, target => target.DrawGlyphRun(id, paint)));
        }

        if (mark.Stroke is { } stroke && MarkWriter.ToStroke(stroke, (stroke.Matrix * toList * toRun).MeanScale) is { } style)
        {
            StrokeId line = builder.AddStroke(style);
            writer.PaintShape(stroke.Paint, strokeAlpha, toRun, area, (target, paint) => Draw(target, target => target.DrawGlyphRun(id, null, line, paint)));
        }

        writer.CloseLayer(layer);

        void Draw(DisplayListBuilder target, Action<DisplayListBuilder> draw)
        {
            if (isPlain)
            {
                draw(target);
                return;
            }

            target.PushTransform(transform);
            draw(target);
            target.PopTransform();
        }
    }

    private static GlyphRun? Create(TextMark mark, double size, in PdfMatrix pageToRun)
    {
        int count = mark.Glyphs.Length;
        uint[] ids = new uint[count];
        float[] advances = new float[count];
        var offsets = new PointF[count];
        var clusters = new GlyphCluster[count];
        var text = new StringBuilder();
        PdfPoint origin = pageToRun.Transform(mark.Glyphs[0].Origin);
        PdfPoint current = origin;
        for (int i = 0; i < count; i++)
        {
            TextGlyph glyph = mark.Glyphs[i];
            ids[i] = glyph.GlyphId < mark.Font.Face.GlyphCount ? glyph.GlyphId : 0;
            PdfPoint next = pageToRun.Transform(
                i + 1 < count ? mark.Glyphs[i + 1].Origin : new PdfPoint(glyph.Origin.X + glyph.Advance.X, glyph.Origin.Y + glyph.Advance.Y));
            advances[i] = (float)(next.X - current.X);
            offsets[i] = new PointF(0, (float)(current.Y - origin.Y));
            if (!float.IsFinite(advances[i]) || !offsets[i].IsFinite)
            {
                return null;
            }

            clusters[i] = new GlyphCluster(text.Length, glyph.Text.Length);
            _ = text.Append(glyph.Text);
            current = next;
        }

        var start = new PointF((float)origin.X, (float)origin.Y);
        SyntheticStyle style = mark.Font.Substitute is { } substitute
            ? new SyntheticStyle(substitute.IsSyntheticBold ? (float)size * SyntheticBoldWidth : 0, substitute.IsSyntheticItalic ? SyntheticObliqueAngle : 0)
            : SyntheticStyle.None;
        return !start.IsFinite
            ? null
            : GlyphRun.Create(
                mark.Font.Face, (float)size, ids, GlyphPositions.Create(advances, offsets), start, GlyphOrientation.Horizontal, 0, null, text.ToString(), clusters, new VerticalGlyphForm[count], style);
    }
}
