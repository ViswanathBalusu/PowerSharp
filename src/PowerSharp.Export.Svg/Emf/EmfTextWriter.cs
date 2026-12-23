// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>
/// Writes glyph runs as text (spec 29 FR-SVG-127, SR-SVG-044): a font by name and glyph numbers of it. That shows the same glyphs only where the same font is installed, so it is
/// done for horizontal runs in fonts of the system without synthetic styles; all others are outlines.
/// </summary>
internal sealed class EmfTextWriter
{
    private const int FaceNameLength = 32;

    private readonly Func<FontFace, bool> _isSystemFont;
    private readonly Dictionary<FontFaceId, bool> _known = [];

    /// <summary>Creates a writer.</summary>
    /// <param name="isSystemFont">Tells whether a face is one that the system gives for its name.</param>
    public EmfTextWriter(Func<FontFace, bool> isSystemFont)
    {
        ArgumentNullException.ThrowIfNull(isSystemFont);
        _isSystemFont = isSystemFont;
    }

    /// <summary>Makes the test of a font provider: the name and the style of a face lead to that very face.</summary>
    public static Func<FontFace, bool> InstalledIn(IFontProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return face => provider.Resolve(new FontRequest(face.FamilyName, Bold: face.IsBold, Italic: face.IsItalic)) is { Face: { } found, SyntheticBold: false, SyntheticItalic: false }
            && found.Id == face.Id;
    }

    /// <summary>Tells whether a run can be written as text.</summary>
    /// <param name="run">The run.</param>
    /// <param name="face">Its face.</param>
    public bool CanWrite(GlyphRun run, out FontFace face)
    {
        face = null!;
        if (run.Face is not FontFace font || run.Orientation != GlyphOrientation.Horizontal || !run.SyntheticStyle.IsNone || font.FamilyName.Length >= FaceNameLength || font.FamilyName.Length == 0)
        {
            return false;
        }

        foreach (uint glyph in run.GlyphIds)
        {
            if (glyph is 0 or > ushort.MaxValue)
            {
                return false;
            }
        }

        if (!_known.TryGetValue(font.Id, out bool installed))
        {
            installed = _isSystemFont(font);
            _known.Add(font.Id, installed);
        }

        face = font;
        return installed;
    }

    /// <summary>Writes a run in the EMF+ records, with the place of every glyph ([MS-EMFPLUS] section 2.3.4.6).</summary>
    public static void WritePlus(EmfCanvas canvas, GlyphRun run, FontFace face, ColorF color)
    {
        const ushort IsColor = 0x8000;

        // The size is in world units.
        var font = new EmfBuffer();
        font.U32(EmfPlusCommentWriter.Version);
        font.F32(run.EmSize);
        font.U32(0);
        font.U32((face.IsBold ? 1u : 0u) | (face.IsItalic ? 2u : 0u));
        font.U32(0);
        font.U32((uint)face.FamilyName.Length);
        font.Text(face.FamilyName);
        font.Align();
        ushort index = canvas.Use(EmfPlusObjectType.Font, font.Written);
        EmfBuffer data = canvas.Plus!.Begin(EmfPlusRecordType.DrawDriverString, (ushort)(IsColor | index));
        data.U32(EmfColor.ToArgb(color));

        // Glyph numbers with a point for each, and no matrix.
        data.U32(0);
        data.U32(0);
        data.U32((uint)run.GlyphCount);
        foreach (uint glyph in run.GlyphIds)
        {
            data.U16((ushort)glyph);
        }

        for (int i = 0; i < run.GlyphCount; i++)
        {
            PointF at = run.GetGlyphOrigin(i);
            data.Point(new Vector2(at.X, at.Y));
        }

        canvas.Plus.End();
    }

    /// <summary>Writes a run in the GDI records: one record for each stretch of glyphs on a line that runs to the right ([MS-EMF] section 2.3.5.8).</summary>
    public static void WriteGdi(EmfCanvas canvas, GlyphRun run, FontFace face, ColorF color)
    {
        EmfRecordWriter records = canvas.Records;
        records.Write(EmfRecordType.SetTextColor, EmfColor.ToColorRef(color));
        const uint BaselineAlign = 0x0018;
        records.Write(EmfRecordType.SetTextAlign, BaselineAlign);
        canvas.State.Select(EmfGdiObjectKind.Font, EmfRecordType.ExtCreateFontIndirectW, Font(canvas, run.EmSize, face));
        var origins = new PointF[run.GlyphCount];
        run.CopyGlyphOrigins(origins);
        double lastAdvance = face.GetGlyphMetrics((ushort)run.GetGlyphId(run.GlyphCount - 1)).Advance * (double)run.EmSize / face.UnitsPerEm;
        for (int start = 0; start < origins.Length;)
        {
            int y = canvas.State.ToUnits(origins[start].Y);
            int end = start + 1;
            while (end < origins.Length && canvas.State.ToUnits(origins[end].Y) == y && origins[end].X >= origins[end - 1].X)
            {
                end++;
            }

            WriteLine(canvas, run.GlyphIds[start..end], origins.AsSpan(start, end - start), y, lastAdvance);
            start = end;
        }
    }

    /// <summary>Gets the advances of glyphs in logical units: the differences of the rounded positions, so that rounding does not add up.</summary>
    /// <param name="state">The state, which has the units.</param>
    /// <param name="origins">The places of the glyphs, from left to right.</param>
    /// <param name="last">The advance of the last glyph.</param>
    public static int[] Advances(EmfStateWriter state, ReadOnlySpan<PointF> origins, double last)
    {
        int[] result = new int[origins.Length];
        int at = state.ToUnits(origins[0].X);
        for (int i = 0; i < result.Length; i++)
        {
            int next = state.ToUnits(i + 1 < origins.Length ? origins[i + 1].X : origins[i].X + last);
            result[i] = Math.Max(0, next - at);
            at = next;
        }

        return result;
    }

    private static void WriteLine(EmfCanvas canvas, ReadOnlySpan<uint> glyphs, ReadOnlySpan<PointF> origins, int y, double lastAdvance)
    {
        const uint Advanced = 2;
        const uint GlyphIndex = 0x10;
        const int HeaderBytes = 76;
        EmfRecordWriter records = canvas.Records;
        EmfBuffer data = records.Begin(EmfRecordType.ExtTextOutW);
        records.EmptyBounds();
        data.U32(Advanced);
        data.F32(1f);
        data.F32(1f);
        data.I32(canvas.State.ToUnits(origins[0].X));
        data.I32(y);
        data.U32((uint)glyphs.Length);
        data.U32(HeaderBytes);
        data.U32(GlyphIndex);

        // An empty rectangle: it neither clips nor paints.
        records.EmptyBounds();
        int textBytes = ((glyphs.Length * 2) + 3) & ~3;
        data.U32((uint)(HeaderBytes + textBytes));
        int start = data.Length;
        foreach (uint glyph in glyphs)
        {
            data.U16((ushort)glyph);
        }

        data.Align(start);
        foreach (int advance in Advances(canvas.State, origins, lastAdvance))
        {
            data.I32(advance);
        }

        records.End();
    }

    // LogFontPanose ([MS-EMF] section 2.2.16): a LogFont, two names, and fields that say nothing.
    private static byte[] Font(EmfCanvas canvas, float emSize, FontFace face)
    {
        const byte DefaultCharset = 1;
        const int Bytes = 320;
        var data = new EmfBuffer(Bytes);

        // A negative height is the em size.
        data.I32(-Math.Max(1, canvas.State.ToUnits(emSize)));
        data.I32(0);
        data.I32(0);
        data.I32(0);
        data.I32(Math.Clamp(face.Weight, 1, 1000));
        data.U8(face.IsItalic ? (byte)1 : (byte)0);
        data.U8(0);
        data.U8(0);
        data.U8(DefaultCharset);
        data.U32(0);
        data.Text(face.FamilyName);
        data.Append(Bytes - data.Length).Clear();
        return data.Written.ToArray();
    }
}
