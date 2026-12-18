// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The Thai and Lao shaper (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-177): decomposes SARA AM into NIKHAHIT and SARA AA when the
/// face has no glyph for it, and leaves the positioning of the marks to the face's <c>mark</c> and <c>mkmk</c> lookups and to the
/// fallback mark positioning.
/// </summary>
/// <remarks>
/// <para>
/// Thai SARA AM (U+0E33) and Lao SARA AM (U+0EB3) are a nikhahit (U+0E4D, U+0ECD), a mark above the base consonant, followed by SARA
/// AA (U+0E32, U+0EB2), a spacing vowel. Their Unicode decomposition is a compatibility one, so the normalization stage leaves them
/// alone. When the face maps the parts but not the character, the character is replaced by the two parts; when it maps the character,
/// or lacks a glyph for either part, nothing is done (the character stays one glyph, unmapped when the face lacks it, since two missing
/// glyphs are no better than one). The nikhahit moves in front of the tone marks (Thai U+0E48 to U+0E4B, Lao U+0EC8 to U+0ECB) that sit
/// directly before the character, since the nikhahit stands next to the consonant and the tone mark above it: consonant, tone mark and
/// SARA AM become consonant, nikhahit, tone mark and SARA AA. Both parts take the cluster of the SARA AM; the finishing stage merges
/// clusters that cross.
/// </para>
/// <para>
/// A face that has a glyph for SARA AM keeps it: the face's own <c>ccmp</c> decomposes it where it wants to. The legacy Windows
/// private-use fallback for fonts without layout tables is not implemented (P2).
/// </para>
/// </remarks>
internal sealed class ThaiShaper : ScriptShaper
{
    private const int ThaiSaraAm = 0x0E33;
    private const int ThaiSaraAa = 0x0E32;
    private const int ThaiNikhahit = 0x0E4D;
    private const int LaoSaraAm = 0x0EB3;
    private const int LaoSaraAa = 0x0EB2;
    private const int LaoNikhahit = 0x0ECD;

    private ThaiShaper()
    {
    }

    /// <summary>Gets the shared Thai and Lao shaper.</summary>
    public static ThaiShaper Instance { get; } = new();

    /// <inheritdoc />
    public override void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        if (!HasDecomposable(buffer, face))
        {
            return;
        }

        buffer.ClearOutput();
        while (buffer.Index < buffer.Count)
        {
            int codePoint = buffer.Current.CodePoint;
            if (IsSaraAm(codePoint, out int nikhahit, out int saraAa) && NeedsDecomposition(face, codePoint, nikhahit, saraAa) && buffer.CanGrow(1))
            {
                Decompose(buffer, nikhahit, saraAa);
            }
            else
            {
                buffer.NextGlyph();
            }
        }

        buffer.SwapBuffers();
    }

    private static bool HasDecomposable(ShapingBuffer buffer, FontFace face)
    {
        foreach (ref readonly GlyphInfo info in buffer.Info)
        {
            if (IsSaraAm(info.CodePoint, out int nikhahit, out int saraAa) && NeedsDecomposition(face, info.CodePoint, nikhahit, saraAa))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSaraAm(int codePoint, out int nikhahit, out int saraAa)
    {
        switch (codePoint)
        {
            case ThaiSaraAm:
                (nikhahit, saraAa) = (ThaiNikhahit, ThaiSaraAa);
                return true;
            case LaoSaraAm:
                (nikhahit, saraAa) = (LaoNikhahit, LaoSaraAa);
                return true;
            default:
                (nikhahit, saraAa) = (0, 0);
                return false;
        }
    }

    private static bool NeedsDecomposition(FontFace face, int saraAm, int nikhahit, int saraAa)
    {
        return !face.TryGetGlyph(saraAm, out _) && face.TryGetGlyph(nikhahit, out _) && face.TryGetGlyph(saraAa, out _);
    }

    private static bool IsToneMark(int codePoint)
    {
        return codePoint is (>= 0x0E48 and <= 0x0E4B) or (>= 0x0EC8 and <= 0x0ECB);
    }

    /// <summary>Replaces the character at the cursor by the nikhahit, which goes before the tone marks in front of it, and the SARA AA.</summary>
    private static void Decompose(ShapingBuffer buffer, int nikhahit, int saraAa)
    {
        ref GlyphInfo mark = ref buffer.OutputGlyph(0);
        mark.CodePoint = nikhahit;
        Span<GlyphInfo> output = buffer.Output;
        int tones = 0;
        while (tones < output.Length - 1 && IsToneMark(output[output.Length - 2 - tones].CodePoint))
        {
            tones++;
        }

        if (tones > 0)
        {
            // The nikhahit, written last, moves in front of the tone marks.
            GlyphInfo moved = output[^1];
            output[(output.Length - 1 - tones)..^1].CopyTo(output[(output.Length - tones)..]);
            output[output.Length - 1 - tones] = moved;
        }

        buffer.OutputGlyph(0).CodePoint = saraAa;
        buffer.SkipGlyph();
    }
}
