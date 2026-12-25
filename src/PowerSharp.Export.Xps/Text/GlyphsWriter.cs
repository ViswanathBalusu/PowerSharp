// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Xml;
using PowerSharp.Export.Xps.Fonts;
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

        if (rendition.OutlinesText)
        {
            if (!emitter.IsTextOnly)
            {
                GlyphOutlineWriter.WriteRun(emitter, run, fill, stroke, strokePaint);
            }

            return;
        }

        if (rendition.Embedding.IsRestricted(run.Face))
        {
            if (!emitter.IsTextOnly)
            {
                rendition.Embedding.Refuse(run.Face);
                rendition.OutlinedFonts.Add(run.Face.Identity.Family);
                GlyphOutlineWriter.WriteRun(emitter, run, fill, stroke, strokePaint);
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
                GlyphOutlineWriter.WriteRun(emitter, run, fill, stroke, strokePaint);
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
                color = XpsBrushWriter.FormatColor(emitter.Tint(((SolidPaint)fill).Color));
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

            // A glyph outline lies in the space of its glyph, where only a solid brush means the same.
            outlined |= fill is not null && fill.Kind != PaintKind.Solid && Array.Exists(glyphs, g => g.GlyphId is 0 or > ushort.MaxValue);
            if (outlined)
            {
                GlyphOutlineWriter.WriteRun(emitter, run, fill, stroke, strokePaint);
                brush = null;
                color = Transparent;
            }
        }

        // Glyph 0 is never referenced (FR-XPS-075): the clusters that hold one are drawn as outlines, with transparent text of another glyph (FR-XPS-063).
        bool drawsMissing = !emitter.IsTextOnly && !outlined && fill is not null && XpsRendition.IsVisible(fill);
        for (int start = 0; start < clusters.Length;)
        {
            bool missing = GlyphOutlineWriter.HasMissing(glyphs, clusters[start]);
            int end = start + 1;
            while (end < clusters.Length && GlyphOutlineWriter.HasMissing(glyphs, clusters[end]) == missing)
            {
                end++;
            }

            ReadOnlySpan<TextCluster> segment = clusters.AsSpan(start, end - start);
            start = end;
            if (missing)
            {
                if (drawsMissing)
                {
                    foreach (TextCluster cluster in segment)
                    {
                        for (int g = 0; g < cluster.GlyphCount; g++)
                        {
                            GlyphOutlineWriter.WriteGlyph(emitter, run, glyphs[cluster.FirstGlyph + g], fill!, rendition.Options.Fonts.SyntheticBold);
                        }
                    }
                }

                WriteMissingText(rendition, emitter, run, font, glyphs, segment, page);
            }
            else if (vertical)
            {
                BidiGlyphsLayout.WriteVertical(emitter, run, font, glyphs, segment, color);
            }
            else
            {
                WriteRow(emitter, run, font, IndicesBuilder.Build(run, glyphs, segment), color, brush, rendition.Options.Fonts);
            }
        }

        if (drawsMissing)
        {
            SyntheticStyleWriter.WriteBold(emitter, run, fill!, rendition.Options.Fonts.SyntheticBold);
        }
    }

    // The text of clusters that are drawn as outlines: one invisible glyph per cluster, of the font of the run, or of the fallback font when the run has only glyph 0.
    private static void WriteMissingText(
        XpsRendition rendition, XpsPageEmitter emitter, GlyphRun run, XpsFont font, IndexedGlyph[] glyphs, ReadOnlySpan<TextCluster> clusters, DisplayList page)
    {
        int textStart = clusters[0].Start;
        int textEnd = clusters[^1].Start + clusters[^1].Length;
        if (textEnd == textStart)
        {
            return;
        }

        uint standIn = Array.Find(glyphs, static glyph => glyph.GlyphId is not 0 and <= ushort.MaxValue).GlyphId;
        if (standIn == 0)
        {
            if (!rendition.Embedding.TryGetFallback(page, out IFontFaceRef? source, out PowerSharp.Text.Fonts.FontFace? engine)
                || !engine.TryGetGlyph(' ', out ushort space)
                || !rendition.Fonts.TryUse(source, XpsFontMode.Subset, [space], out XpsFont? fallback))
            {
                return;
            }

            rendition.UseFont(fallback);
            font = fallback;
            standIn = space;
        }

        var indices = new System.Text.StringBuilder();
        double left = double.MaxValue;
        double right = double.MinValue;
        foreach (TextCluster cluster in clusters)
        {
            double width = 0d;
            for (int g = 0; g < cluster.GlyphCount; g++)
            {
                IndexedGlyph glyph = glyphs[cluster.FirstGlyph + g];
                width += glyph.CellWidth;
                left = Math.Min(left, glyph.CellLeft);
                right = Math.Max(right, glyph.CellLeft + glyph.CellWidth);
            }

            if (cluster.Length == 0)
            {
                continue;
            }

            if (indices.Length != 0)
            {
                _ = indices.Append(';');
            }

            if (cluster.Length > 1)
            {
                _ = indices.Append(CultureInfo.InvariantCulture, $"({cluster.Length}:1)");
            }

            _ = indices.Append(CultureInfo.InvariantCulture, $"{standIn},{FormatAdvance(width, run.EmSize)}");
        }

        // The cells of a vertical run follow each other down the page.
        bool isVertical = run.Orientation == GlyphOrientation.Vertical;
        double originX = isVertical ? run.Origin.X : run.IsRightToLeft ? right : left;
        double originY = isVertical ? run.Origin.Y + (left - run.Origin.X) : run.Origin.Y;
        string text = IndicesBuilder.Escape(run.SourceText.AsSpan(textStart, textEnd - textStart));
        Element(emitter, run, font, run.EmSize, originX, originY, indices.ToString(), text, Transparent, brush: null, bold: false, transform: null, level: isVertical ? 0 : null);
    }

    private static string FormatAdvance(double width, double emSize)
    {
        return Math.Max(0d, Math.Round(100d * width / emSize, 2, MidpointRounding.AwayFromZero)).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static void WriteRow(XpsPageEmitter emitter, GlyphRun run, XpsFont font, GlyphsText text, string? color, IXpsBrush? brush, XpsFontOptions options)
    {
        SyntheticStyle style = run.SyntheticStyle;
        string? transform = SyntheticStyleWriter.Oblique(run);
        Element(emitter, run, font, run.EmSize, text.OriginX, run.Origin.Y, text.Indices, text.UnicodeString, color, brush,
            style.IsBold && options.SyntheticBold == XpsSyntheticBold.StyleSimulation, transform);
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
        string advance = FormatAdvance(step, run.EmSize);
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

    internal static void Element(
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
