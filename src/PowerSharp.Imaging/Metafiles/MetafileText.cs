// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>One output of text.</summary>
internal sealed class TextCall
{
    internal const uint Opaque = 0x2;
    internal const uint Clipped = 0x4;
    internal const uint GlyphIndex = 0x10;
    internal const uint RightToLeft = 0x80;

    /// <summary>Gets the characters; empty when <see cref="Glyphs"/> is set.</summary>
    internal string Text { get; init; } = "";

    /// <summary>Gets the glyphs of the selected font, for text that was laid out before it was recorded.</summary>
    internal ushort[]? Glyphs { get; init; }

    /// <summary>Gets the reference point in logical units.</summary>
    internal Vector2 Reference { get; init; }

    internal GdiBox? Rectangle { get; init; }

    internal uint Options { get; init; }

    /// <summary>Gets the distance from each character to the next in logical units, or <see langword="null"/> for the font's own.</summary>
    internal float[]? Dx { get; init; }

    /// <summary>Gets the distance upwards from each character to the next, or <see langword="null"/>.</summary>
    internal float[]? Dy { get; init; }

    /// <summary>Gets a value that tells whether the text follows the whole transform (GM_ADVANCED) and not only its scale.</summary>
    internal bool IsAdvanced { get; init; }
}

/// <summary>A stretch of glyphs of one face, in the em space of its font.</summary>
internal sealed record TextPiece(FontFace Face, SyntheticStyle Style, uint[] Glyphs, float[] Advances, PointF[] Offsets, GlyphCluster[] Clusters, string Text, bool IsRightToLeft)
{
    internal float Width { get; } = Sum(Advances);

    /// <summary>Creates the run of the stretch.</summary>
    internal GlyphRun CreateRun(float emSize, Vector2 origin)
    {
        return GlyphRun.Create(
            Face, emSize, Glyphs, GlyphPositions.Create(Advances, Offsets), new PointF(origin.X, origin.Y), GlyphOrientation.Horizontal,
            IsRightToLeft ? 1 : 0, null, Text, Clusters, new VerticalGlyphForm[Glyphs.Length], Style);
    }

    private static float Sum(float[] values)
    {
        float sum = 0f;
        foreach (float value in values)
        {
            sum += value;
        }

        return sum;
    }
}

/// <summary>Lays out and draws the text of metafiles through the font system of chapter 12 (FR-IMG-401, spec 14 section 6.7.6).</summary>
internal sealed class MetafileText
{
    // The synthetic styles of the library: an embolden of 1/32 em and an oblique of 12 degrees.
    private const float SyntheticBoldWidth = 1f / 32f;
    private const float SyntheticObliqueAngle = 12f * (MathF.PI / 180f);

    private readonly LogFontResolver _fonts;

    internal MetafileText(LogFontResolver fonts)
    {
        _fonts = fonts;
    }

    internal LogFontResolver Fonts => _fonts;

    /// <summary>Draws text with the state of a device context.</summary>
    internal void Draw(GdiPlayer player, TextCall call)
    {
        DeviceContext dc = player.Dc;
        // In a right-to-left layout the glyphs stay upright: the text is laid out without the mirroring and its box is mirrored.
        bool mirrored = RtlLayout.IsRightToLeft(dc);
        Matrix3x2 toDevice = player.UnmirroredToDevice;
        if (_fonts.Resolve(dc.Font) is not { } font)
        {
            return;
        }

        if (call.Glyphs is not null && !font.IsRequested)
        {
            // The numbers mean other glyphs in another font.
            player.Session.Approximated("glyph indexes of a font that is not available");
            return;
        }

        Matrix3x2 space = TextSpace(toDevice, call.IsAdvanced);
        int escapement = call.IsAdvanced || toDevice.GetDeterminant() >= 0 ? dc.Font.Escapement : -(dc.Font.Escapement % 3600);
        float height = dc.Font.Height;
        if (height == 0)
        {
            // 12 points of the reference device.
            float unit = MathF.Sqrt((space.M21 * space.M21) + (space.M22 * space.M22));
            height = unit > 0 ? -(float)(12 / 72.0 * 25.4 * player.Resolution.Y) / unit : 0;
        }

        float em = font.EmSize(height);
        if (!(em > 0) || !float.IsFinite(em))
        {
            return;
        }

        float stretch = font.WidthScale(dc.Font.Width, em);
        List<TextPiece> pieces = Layout(font, em, stretch, call, dc);
        float width = 0f;
        foreach (TextPiece piece in pieces)
        {
            width += piece.Width * stretch;
        }

        FontMetrics metrics = font.Face.Metrics;
        float unitScale = em / font.Face.UnitsPerEm;
        float ascent = metrics.WinAscent * unitScale;
        float descent = metrics.WinDescent * unitScale;
        bool updatesPosition = (dc.TextAlign & 1) != 0;
        Vector2 reference = updatesPosition ? dc.Position : call.Reference;
        uint align = dc.TextAlign & 6;
        if (mirrored && align != 6)
        {
            align = align == 2 ? 0u : 2u;
        }

        float left = align switch { 2 => -width, 6 => -width / 2f, _ => 0f };
        float baseline = (dc.TextAlign & 0x18) switch { 0 => ascent, 8 => -descent, _ => 0f };

        var device = Vector2.Transform(reference, player.LogicalToDevice);
        Matrix3x2 matrix = MappingTransform.Multiply(Rotation(escapement), space) * Matrix3x2.CreateTranslation(device);
        if (updatesPosition)
        {
            MovePosition(player, matrix, reference, align switch { 2 => -width, 6 => 0f, _ => width });
        }

        if (!Matrix3x2.Invert(matrix, out _) || !MappingTransform.IsFinite(matrix))
        {
            return;
        }

        List<RectangleF> lines = DecorationLines(dc.Font, metrics, unitScale, left, baseline, width);
        if (player.Bracket.IsOpen)
        {
            AppendOutlines(player.Bracket, pieces, em, stretch, left, baseline, matrix, lines);
            return;
        }

        if (!player.BeginText(call))
        {
            return;
        }

        MetafileCanvas canvas = player.Canvas;
        SolidPaint background = MetafileCanvas.Solid(dc.Palette.Resolve(dc.BackgroundColor));
        SolidPaint foreground = MetafileCanvas.Solid(dc.Palette.Resolve(dc.TextColor));
        using BuilderScope scope = canvas.Builder.Transform(matrix);
        if (dc.IsOpaque && width != 0)
        {
            canvas.Fill(ClipRegion.BuildPath([RectangleF.FromEdges(Math.Min(left, left + width), baseline - ascent, Math.Max(left, left + width), baseline + descent)]), FillRule.NonZero, background);
        }

        DrawPieces(canvas, pieces, em, stretch, new Vector2(left, baseline), foreground);
        if (lines.Count > 0)
        {
            canvas.Fill(ClipRegion.BuildPath([.. lines]), FillRule.NonZero, foreground);
        }
    }

    /// <summary>Draws stretches of glyphs one after the other from a point of the baseline.</summary>
    internal static void DrawPieces(MetafileCanvas canvas, List<TextPiece> pieces, float em, float stretch, Vector2 origin, Paint paint)
    {
        DisplayListBuilder builder = canvas.Builder;
        using BuilderScope scope = builder.Transform(Matrix3x2.CreateScale(stretch, 1f));
        float x = origin.X / stretch;
        foreach (TextPiece piece in pieces)
        {
            builder.DrawGlyphRun(builder.AddGlyphRun(piece.CreateRun(em, new Vector2(x, origin.Y))), builder.AddPaint(paint));
            x += piece.Width;
        }
    }

    /// <summary>Creates the stretch of glyphs that are given by number.</summary>
    internal static TextPiece CreateGlyphPiece(ResolvedFont font, ReadOnlySpan<ushort> glyphs, float em, float stretch, float[]? dx, float[]? dy, float extra)
    {
        uint[] ids = new uint[glyphs.Length];
        float[] advances = new float[glyphs.Length];
        var offsets = new PointF[glyphs.Length];
        float rise = 0f;
        for (int i = 0; i < glyphs.Length; i++)
        {
            int glyph = glyphs[i] < font.Face.GlyphCount ? glyphs[i] : 0;
            ids[i] = (uint)glyph;
            advances[i] = dx is not null
                ? dx[i] / stretch
                : (font.Face.GetGlyphMetrics((ushort)glyph).Advance * em / font.Face.UnitsPerEm) + (extra / stretch);
            offsets[i] = new PointF(0, -rise);
            rise += dy?[i] ?? 0f;
        }

        return new TextPiece(font.Face, StyleOf(font.SyntheticBold, font.SyntheticItalic), ids, advances, offsets, new GlyphCluster[ids.Length], "", false);
    }

    /// <summary>Splits text into stretches of one direction and one face, in visual order.</summary>
    internal List<TextPiece> LayoutText(ResolvedFont font, LogFont request, string text, bool rightToLeft, float em, float stretch, float[]? dx, float[]? dy, float extra, float breakExtra)
    {
        var pieces = new List<TextPiece>();
        text = Clean(text, font.Face, request.Charset);
        if (text.Length == 0)
        {
            return pieces;
        }

        bool hasRightToLeft = rightToLeft;
        foreach (char c in text)
        {
            // Hebrew is the first script that runs from right to left.
            hasRightToLeft |= c >= '\u0590';
        }

        if (!hasRightToLeft)
        {
            AddRun(pieces, font, request, text, 0, text.Length, false, em, stretch, dx, dy, extra, breakExtra);
            return pieces;
        }

        var paragraph = BidiParagraph.Create(text, rightToLeft ? BidiDirection.RightToLeft : BidiDirection.LeftToRight);
        int[] order = new int[text.Length];
        paragraph.ReorderLine(0, text.Length, order);
        int start = 0;
        while (start < order.Length)
        {
            int end = start + 1;
            int step = end < order.Length ? order[end] - order[start] : 1;
            step = step == -1 ? -1 : 1;
            while (end < order.Length && order[end] - order[end - 1] == step && paragraph.Levels[order[end]] == paragraph.Levels[order[start]])
            {
                end++;
            }

            bool odd = (paragraph.Levels[order[start]] & 1) != 0;
            int first = Math.Min(order[start], order[end - 1]);
            AddRun(pieces, font, request, text, first, end - start, odd, em, stretch, dx, dy, extra, breakExtra);
            start = end;
        }

        return pieces;
    }

    private List<TextPiece> Layout(ResolvedFont font, float em, float stretch, TextCall call, DeviceContext dc)
    {
        if (call.Glyphs is { } glyphs)
        {
            return glyphs.Length == 0 ? [] : [CreateGlyphPiece(font, glyphs, em, stretch, call.Dx, call.Dy, dc.CharacterExtra)];
        }

        // TA_RTLREADING has the value 0x100.
        bool rightToLeft = (call.Options & TextCall.RightToLeft) != 0 || (dc.TextAlign & 0x100) != 0;
        return LayoutText(font, dc.Font, call.Text, rightToLeft, em, stretch, call.Dx, call.Dy, dc.CharacterExtra, dc.BreakExtra);
    }

    // Control characters take no part in shaping, lone surrogates are replaced, and the codes of a symbol font move to its private-use range.
    private static string Clean(string text, FontFace face, byte charset)
    {
        return string.Create(text.Length, (text, face, charset), static (result, state) =>
        {
            (string source, FontFace font, byte set) = state;
            bool symbol = set == CharsetEncoding.Symbol || font.IsSymbolFont;
            for (int i = 0; i < result.Length; i++)
            {
                char c = source[i];
                if (symbol && c is >= ' ' and < '\u0100' && font.TryGetGlyph(0xF000 + c, out _))
                {
                    c = (char)(0xF000 + c);
                }
                else if (char.IsControl(c))
                {
                    c = ' ';
                }
                else if (char.IsHighSurrogate(c) ? i + 1 >= source.Length || !char.IsLowSurrogate(source[i + 1])
                    : char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(source[i - 1])))
                {
                    c = '\uFFFD';
                }

                result[i] = c;
            }
        });
    }

    private void AddRun(
        List<TextPiece> pieces, ResolvedFont font, LogFont request, string text, int start, int length, bool rightToLeft,
        float em, float stretch, float[]? dx, float[]? dy, float extra, float breakExtra)
    {
        int insertAt = pieces.Count;
        int at = start;
        int end = start + length;
        FontFace? current = null;
        for (int i = start; i < end;)
        {
            int units = char.IsHighSurrogate(text[i]) && i + 1 < end ? 2 : 1;
            int codePoint = units == 2 ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
            FontFace face = current ?? font.Face;
            if (!IsNeutral(codePoint))
            {
                face = font.Face.TryGetGlyph(codePoint, out _) ? font.Face : _fonts.FindFallback(codePoint, request.Weight >= 600, request.Italic) ?? font.Face;
            }

            if (current is not null && !ReferenceEquals(face, current))
            {
                Insert(current, at, i - at);
                at = i;
            }

            current = face;
            i += units;
        }

        Insert(current ?? font.Face, at, end - at);

        // The stretches of a right-to-left run stand in reverse order.
        void Insert(FontFace face, int first, int count)
        {
            SyntheticStyle style = ReferenceEquals(face, font.Face) ? StyleOf(font.SyntheticBold, font.SyntheticItalic) : SyntheticStyle.None;
            TextPiece piece = Shape(face, style, text, first, count, rightToLeft, em, stretch, dx, dy, extra, breakExtra);
            pieces.Insert(rightToLeft ? insertAt : pieces.Count, piece);
        }
    }

    private static TextPiece Shape(
        FontFace face, SyntheticStyle style, string text, int start, int length, bool rightToLeft,
        float em, float stretch, float[]? dx, float[]? dy, float extra, float breakExtra)
    {
        TextDirection direction = rightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight;
        ShapedText shaped = TextShaper.Shared.Shape(text, start, length, new ShapingRequest(face, em, direction, ScriptTag.Unspecified, LanguageSystemTag.Default, false));
        int count = shaped.GlyphCount;
        float scale = em / face.UnitsPerEm;
        uint[] ids = new uint[count];
        float[] advances = new float[count];
        var offsets = new PointF[count];
        var clusters = new GlyphCluster[count];
        for (int i = 0; i < count; i++)
        {
            GlyphPosition position = shaped.Positions[i];
            ids[i] = shaped.GlyphIds[i];
            advances[i] = position.XAdvance * scale;
            offsets[i] = new PointF(position.XOffset * scale, -position.YOffset * scale);
            Range range = shaped.GetClusterRange(i);
            clusters[i] = new GlyphCluster(range.Start.Value - start, range.End.Value - range.Start.Value);
        }

        for (int first = 0; first < count;)
        {
            int next = first + 1;
            float natural = advances[first];
            while (next < count && clusters[next].Start == clusters[first].Start)
            {
                natural += advances[next++];
            }

            // Every cluster is as wide as the characters it stands for.
            int from = start + clusters[first].Start;
            float wanted = dx is null ? natural : 0f;
            float rise = 0f;
            for (int c = 0; dy is not null && c < from; c++)
            {
                rise += dy[c];
            }

            for (int c = from; c < from + clusters[first].Length; c++)
            {
                wanted += dx is not null ? dx[c] / stretch : (extra + (text[c] == ' ' ? breakExtra : 0f)) / stretch;
            }

            advances[next - 1] += wanted - natural;
            for (int i = first; rise != 0f && i < next; i++)
            {
                offsets[i] = new PointF(offsets[i].X, offsets[i].Y - rise);
            }

            first = next;
        }

        return new TextPiece(face, style, ids, advances, offsets, clusters, text.Substring(start, length), rightToLeft);
    }

    private static SyntheticStyle StyleOf(bool bold, bool italic)
    {
        return new SyntheticStyle(bold ? SyntheticBoldWidth : 0f, italic ? SyntheticObliqueAngle : 0f);
    }

    private static bool IsNeutral(int codePoint)
    {
        return CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.NonSpacingMark
            or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark;
    }

    // Without GM_ADVANCED text is upright whatever the transform mirrors or turns: only the lengths of its axes count, and the escapement
    // turns the other way when the transform mirrors. With it, text is mirrored like everything else. Both were measured with GDI.
    private static Matrix3x2 TextSpace(in Matrix3x2 toDevice, bool advanced)
    {
        if (advanced)
        {
            return new Matrix3x2(toDevice.M11, toDevice.M12, toDevice.M21, toDevice.M22, 0, 0);
        }

        float x = MathF.Sqrt((toDevice.M11 * toDevice.M11) + (toDevice.M12 * toDevice.M12));
        float y = MathF.Sqrt((toDevice.M21 * toDevice.M21) + (toDevice.M22 * toDevice.M22));
        return new Matrix3x2(x, 0, 0, y, 0, 0);
    }

    // Counterclockwise as the reader sees it, in a space with y down.
    private static Matrix3x2 Rotation(int tenths)
    {
        if (tenths % 3600 == 0)
        {
            return Matrix3x2.Identity;
        }

        (double sin, double cos) = DeterministicMath.SinCos(tenths % 3600 * Math.PI / 1800);
        return new Matrix3x2((float)cos, (float)-sin, (float)sin, (float)cos, 0, 0);
    }

    private static void MovePosition(GdiPlayer player, in Matrix3x2 text, Vector2 reference, float distance)
    {
        if (distance != 0 && Matrix3x2.Invert(player.LogicalToDevice, out Matrix3x2 inverse))
        {
            var end = Vector2.Transform(Vector2.Transform(new Vector2(distance, 0), text), inverse);
            player.Dc.Position = float.IsFinite(end.X) && float.IsFinite(end.Y) ? end : reference;
        }
    }

    // OpenType gives the position of the top of both lines.
    internal static List<RectangleF> DecorationLines(LogFont font, FontMetrics metrics, float scale, float left, float baseline, float width)
    {
        var lines = new List<RectangleF>();
        float from = Math.Min(left, left + width);
        if (font.Underline && width != 0)
        {
            lines.Add(new RectangleF(from, baseline - (metrics.UnderlinePosition * scale), Math.Abs(width), Math.Max(metrics.UnderlineThickness, 1) * scale));
        }

        if (font.StrikeOut && width != 0)
        {
            lines.Add(new RectangleF(from, baseline - (metrics.StrikeoutPosition * scale), Math.Abs(width), Math.Max(metrics.StrikeoutSize, 1) * scale));
        }

        return lines;
    }

    private static void AppendOutlines(PathBracket bracket, List<TextPiece> pieces, float em, float stretch, float left, float baseline, in Matrix3x2 matrix, List<RectangleF> lines)
    {
        Matrix3x2 glyphs = Matrix3x2.CreateScale(stretch, 1f) * matrix;
        float x = left / stretch;
        foreach (TextPiece piece in pieces)
        {
            bracket.Add(PathTransform.Transform(GlyphRunGeometry.GetOutline(piece.CreateRun(em, new Vector2(x, baseline)), piece.Style), glyphs));
            x += piece.Width;
        }

        if (lines.Count > 0)
        {
            bracket.Add(PathTransform.Transform(ClipRegion.BuildPath([.. lines]), matrix));
        }
    }
}
