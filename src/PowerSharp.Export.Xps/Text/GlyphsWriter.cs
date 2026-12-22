// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Xps.Fonts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Xml;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Export;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Text;

/// <summary>Writes glyph runs as <c>Glyphs</c> and <c>Path</c> elements (spec 28 FR-XPS-060 to FR-XPS-067, FR-XPS-071, FR-XPS-075).</summary>
internal static class GlyphsWriter
{
    private const string Transparent = "#00000000";

    public static void Write(XpsRendition rendition, XpsPageEmitter emitter, DrawGlyphRunView view, DisplayList page)
    {
        if (page.Resources[view.GlyphRun] is not GlyphRun run)
        {
            throw new ArgumentException("The glyph run of the command is not a glyph run.", nameof(view));
        }

        if (run.GlyphCount == 0)
        {
            return;
        }

        Paint? fill = view.FillPaint is { } f ? page.Resources[f] : null;
        Paint? strokePaint = view.StrokePaint is { } s ? page.Resources[s] : null;
        StrokeStyle? stroke = view.Stroke is { } t ? page.Resources[t] : null;

        if (rendition.Embedding.IsRestricted(run.Face))
        {
            if (!emitter.IsTextOnly)
            {
                rendition.Embedding.Refuse(run.Face);
                rendition.OutlinedFonts.Add(run.Face.Identity.Family);
                WriteOutline(emitter, run, fill, stroke, strokePaint);
            }

            WriteFallbackText(rendition, emitter, run, page);
            return;
        }

        uint[] ids = run.GlyphIds.ToArray();
        XpsFontMode mode = rendition.Options.Fonts.Embedding == XpsFontEmbedding.Full ? XpsFontMode.Full : XpsFontMode.Subset;
        if (!rendition.Fonts.TryUse(run.Face, mode, ids, out XpsFont? font))
        {
            // FR-XPS-077: a program that cannot be read is drawn as outlines; its text goes into a fallback font.
            rendition.OutlinedFonts.Add(run.Face.Identity.Family);
            if (!emitter.IsTextOnly)
            {
                WriteOutline(emitter, run, fill, stroke, strokePaint);
            }

            WriteFallbackText(rendition, emitter, run, page);
            return;
        }

        rendition.UseFont(font);
        IFontFaceRef face = font.Face;
        double em = run.EmSize;
        IndexedGlyph[] glyphs = IndicesBuilder.Glyphs(run, id => face.GetHorizontalAdvance(id) * em);
        TextCluster[] clusters = IndicesBuilder.Clusters(run, glyphs);
        SyntheticStyle style = run.SyntheticStyle;

        // Fill of the elements: null writes transparent text over content that was drawn as paths.
        IXpsBrush? brush = null;
        string? color = Transparent;
        bool outlined = false;
        bool vertical = run.Orientation == GlyphOrientation.Vertical;
        if (style.IsOblique && !vertical)
        {
            foreach (IndexedGlyph glyph in glyphs)
            {
                vertical |= glyph.OffsetY != 0d;
            }
        }

        if (!emitter.IsTextOnly)
        {
            if (stroke is not null && strokePaint is not null)
            {
                outlined = true;
            }
            else if (fill is null || !XpsRendition.IsVisible(fill))
            {
                color = Transparent;
            }
            else if (fill.Kind == PaintKind.Solid)
            {
                color = XpsBrushWriter.FormatColor(((SolidPaint)fill).Color);
            }
            else if (fill.Kind is PaintKind.LinearGradient or PaintKind.RadialGradient or PaintKind.Pattern && !vertical && !style.IsOblique
                && emitter.TryGetBrush(fill, out brush))
            {
                color = brush.ReferenceValue;
            }
            else
            {
                outlined = true;
            }

            if (outlined)
            {
                WriteOutline(emitter, run, fill, stroke, strokePaint);
                brush = null;
                color = Transparent;
            }
        }

        // Glyph 0 is never referenced (FR-XPS-075): the clusters that hold one are drawn as outlines.
        int start = 0;
        for (int i = 0; i <= clusters.Length; i++)
        {
            if (i < clusters.Length && !HasMissing(glyphs, clusters[i]))
            {
                continue;
            }

            if (i > start)
            {
                ReadOnlySpan<TextCluster> segment = clusters.AsSpan(start, i - start);
                if (vertical)
                {
                    WritePerGlyph(emitter, run, font, glyphs, segment, color);
                }
                else
                {
                    WriteRow(emitter, run, font, IndicesBuilder.Build(run, glyphs, segment), color, brush, rendition.Options.Fonts);
                }
            }

            if (i < clusters.Length && !emitter.IsTextOnly && !outlined && fill is not null && XpsRendition.IsVisible(fill))
            {
                for (int g = 0; g < clusters[i].GlyphCount; g++)
                {
                    WriteGlyphOutline(emitter, run, glyphs[clusters[i].FirstGlyph + g], fill);
                }
            }

            start = i + 1;
        }

        // FR-XPS-066: the bold strokes of the outlines, in the fill.
        if (!emitter.IsTextOnly && !outlined && style.IsBold && rendition.Options.Fonts.SyntheticBold == XpsSyntheticBold.GlyphsWithOutlineStroke
            && fill is not null && XpsRendition.IsVisible(fill))
        {
            Path outline = GlyphRunGeometry.GetOutline(run, new SyntheticStyle(0f, style.ObliqueAngle));
            emitter.StrokeShape(outline, new StrokeStyle(style.BoldWidth * run.EmSize, join: StrokeJoin.Round), fill);
        }
    }

    private static bool HasMissing(IndexedGlyph[] glyphs, TextCluster cluster)
    {
        for (int g = 0; g < cluster.GlyphCount; g++)
        {
            if (glyphs[cluster.FirstGlyph + g].GlyphId is 0 or > ushort.MaxValue)
            {
                return true;
            }
        }

        return false;
    }

    private static void WriteOutline(XpsPageEmitter emitter, GlyphRun run, Paint? fill, StrokeStyle? stroke, Paint? strokePaint)
    {
        Path outline = GlyphRunGeometry.GetOutline(run);
        if (fill is not null)
        {
            emitter.FillShape(outline, FillRule.NonZero, fill);
        }

        if (stroke is not null && strokePaint is not null)
        {
            emitter.StrokeShape(outline, stroke, strokePaint);
        }
    }

    private static void WriteGlyphOutline(XpsPageEmitter emitter, GlyphRun run, IndexedGlyph glyph, Paint fill)
    {
        Path outline = run.Face.GetOutline(glyph.GlyphId);
        if (outline.IsEmpty)
        {
            return;
        }

        var transforms = new Matrix3x2[run.GlyphCount];
        GlyphRunGeometry.CopyGlyphTransforms(run, run.SyntheticStyle, transforms);
        emitter.FillTransformed(outline, transforms[glyph.Visual], fill);
    }

    private static void WriteRow(XpsPageEmitter emitter, GlyphRun run, XpsFont font, GlyphsText text, string? color, IXpsBrush? brush, XpsFontOptions options)
    {
        SyntheticStyle style = run.SyntheticStyle;
        string? transform = null;
        if (style.IsOblique)
        {
            // FR-XPS-065: a skew about the baseline, with the direction of the display list's own transform.
            Matrix3x2 skew = SyntheticStyle.ObliqueTransform(run.Origin, style.ObliqueAngle);
            transform = XpsNumberFormat.Matrix(skew.M11, skew.M12, skew.M21, skew.M22, skew.M31, skew.M32);
        }

        Element(emitter, run, font, run.EmSize, text.OriginX, run.Origin.Y, text.Indices, text.UnicodeString, color, brush,
            style.IsBold && options.SyntheticBold == XpsSyntheticBold.StyleSimulation, transform);
    }

    // FR-XPS-064: one element per glyph, placed by the glyph transform of the display list (y-up em space), expressed for a y-down element at the origin.
    private static void WritePerGlyph(XpsPageEmitter emitter, GlyphRun run, XpsFont font, IndexedGlyph[] glyphs, ReadOnlySpan<TextCluster> clusters, string? color)
    {
        var transforms = new Matrix3x2[run.GlyphCount];
        GlyphRunGeometry.CopyGlyphTransforms(run, run.SyntheticStyle, transforms);
        double em = run.EmSize;
        foreach (TextCluster cluster in clusters)
        {
            for (int g = 0; g < cluster.GlyphCount; g++)
            {
                IndexedGlyph glyph = glyphs[cluster.FirstGlyph + g];
                Matrix3x2 m = transforms[glyph.Visual];
                string transform = XpsNumberFormat.Matrix(m.M11 / em, m.M12 / em, -m.M21 / em, -m.M22 / em, m.M31, m.M32);
                string? unicode = g == 0 && cluster.Length > 0 ? IndicesBuilder.Escape(run.SourceText.AsSpan(cluster.Start, cluster.Length)) : null;
                string indices = string.Create(CultureInfo.InvariantCulture, $"{glyph.GlyphId}");
                if (unicode is not null && cluster.Length > 1)
                {
                    indices = string.Create(CultureInfo.InvariantCulture, $"({cluster.Length}:1){indices}");
                }

                Element(emitter, run, font, run.EmSize, 0d, 0d, indices, unicode, color, brush: null, bold: false, transform, level: 0);
            }
        }
    }

    // FR-XPS-071: invisible text in a font that may be embedded, spread over the width of the run.
    private static void WriteFallbackText(XpsRendition rendition, XpsPageEmitter emitter, GlyphRun run, DisplayList page)
    {
        if (run.SourceText.Length == 0 || !rendition.Embedding.TryGetFallback(page, out IFontFaceRef? source, out PowerSharp.Text.Fonts.FontFace? engine))
        {
            return;
        }

        if (!engine.TryGetGlyph(' ', out ushort space) || space == 0)
        {
            return;
        }

        var ids = new List<uint>();
        var lengths = new List<int>();
        foreach (System.Text.Rune rune in run.SourceText.EnumerateRunes())
        {
            ids.Add(engine.TryGetGlyph(rune.Value, out ushort id) && id != 0 ? id : space);
            lengths.Add(rune.Utf16SequenceLength);
        }

        if (!rendition.Fonts.TryUse(source, XpsFontMode.Subset, ids.ToArray(), out XpsFont? font))
        {
            return;
        }

        rendition.UseFont(font);
        double width = 0d;
        for (int i = 0; i < run.GlyphCount; i++)
        {
            width += run.Positions.GetAdvance(i);
        }

        double step = width / ids.Count;
        string advance = Math.Max(0d, Math.Round(100d * step / run.EmSize, 2, MidpointRounding.AwayFromZero)).ToString("0.##", CultureInfo.InvariantCulture);
        var indices = new System.Text.StringBuilder();
        for (int i = 0; i < ids.Count; i++)
        {
            if (i != 0)
            {
                _ = indices.Append(';');
            }

            if (lengths[i] > 1)
            {
                _ = indices.Append(CultureInfo.InvariantCulture, $"({lengths[i]}:1)");
            }

            _ = indices.Append(CultureInfo.InvariantCulture, $"{ids[i]},{advance}");
        }

        double origin = run.Origin.X + (run.IsRightToLeft ? width : 0d);
        Element(emitter, run, font, run.EmSize, origin, run.Origin.Y, indices.ToString(), IndicesBuilder.Escape(run.SourceText), Transparent, brush: null, bold: false, transform: null);
    }

    private static void Element(
        XpsPageEmitter emitter,
        GlyphRun run,
        XpsFont font,
        double emSize,
        double originX,
        double originY,
        string indices,
        string? unicode,
        string? color,
        IXpsBrush? brush,
        bool bold,
        string? transform,
        int? level = null)
    {
        if (emitter.IsHidden)
        {
            return;
        }

        emitter.PrepareContent();
        XmlWriter xml = emitter.Page.Xml;
        string ns = emitter.Page.Namespace;
        xml.WriteStartElement("Glyphs", ns);
        int bidi = level ?? run.BidiLevel;
        if ((bidi & 1) != 0)
        {
            xml.WriteAttributeString("BidiLevel", bidi.ToString(CultureInfo.InvariantCulture));
        }

        if (color is not null)
        {
            xml.WriteAttributeString("Fill", color);
        }

        xml.WriteAttributeString("FontRenderingEmSize", XpsNumberFormat.Coordinate(emSize));
        xml.WriteAttributeString("FontUri", string.Create(CultureInfo.InvariantCulture, $"~f{font.Index}"));
        xml.WriteAttributeString("Indices", indices);
        xml.WriteAttributeString("OriginX", XpsNumberFormat.Coordinate(originX));
        xml.WriteAttributeString("OriginY", XpsNumberFormat.Coordinate(originY));
        if (bold)
        {
            xml.WriteAttributeString("StyleSimulations", "BoldSimulation");
        }

        if (unicode is not null)
        {
            xml.WriteAttributeString("UnicodeString", unicode);
        }

        if (run.Language is { } language && IsLanguage(language))
        {
            xml.WriteAttributeString("xml", "lang", null, language);
        }

        if (transform is not null)
        {
            xml.WriteAttributeString("RenderTransform", transform);
        }

        if (color is null)
        {
            brush!.WriteProperty(xml, ns, "Glyphs.Fill");
        }

        xml.WriteEndElement();
    }

    private static bool IsLanguage(string language)
    {
        try
        {
            return FixedPageWriter.NormalizeLanguage(language).Length != 0;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
