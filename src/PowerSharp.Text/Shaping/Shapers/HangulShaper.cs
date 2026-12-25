// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The Hangul shaper (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-176): conjoining jamo are composed to precomposed syllables when
/// the face has them, and are otherwise shaped by the features <c>ljmo</c>, <c>vjmo</c> and <c>tjmo</c>, each for the jamo of its
/// class.
/// </summary>
/// <remarks>
/// <para>
/// Composition is the job of the normalization stage (<see cref="NormalizationStage"/>), which composes a leading consonant and a
/// vowel, and an LV syllable and a trailing consonant, by the algorithm of the Unicode Standard section 3.12 whenever the face maps the
/// syllable, and decomposes a precomposed syllable the face lacks into its jamo. This shaper handles the jamo that are left, a syllable
/// (a leading and a vowel jamo and perhaps a trailing one) at a time. An LV syllable before a trailing jamo that it has no syllable with,
/// as old Hangul has them, goes back to its two jamo when the face has them: the features make the parts of a block for each other, not for
/// a whole syllable.
/// </para>
/// <para>
/// Each jamo gets the mask of the feature of its Hangul_Syllable_Type: <c>ljmo</c> for a Leading_Jamo (U+1100 to U+115F, U+A960 to
/// U+A97C), <c>vjmo</c> for a Vowel_Jamo (U+1160 to U+11A7, U+D7B0 to U+D7C6) and <c>tjmo</c> for a Trailing_Jamo (U+11A8 to U+11FF,
/// U+D7CB to U+D7FB), so a lookup of a feature never touches the jamo of another class, whatever glyphs they share. A vowel or a trailing
/// jamo outside a syllable gets no feature: the forms for a block often have no width and would lie on the character before. The three features
/// are in the shaper's stage of the plan, after <c>ccmp</c> and <c>locl</c> and before <c>rlig</c>, <c>rclt</c>, <c>calt</c>, <c>clig</c> and
/// <c>liga</c>. The shaper serves the scripts Hangul and Korean (<c>Kore</c>).
/// </para>
/// <para>
/// A tone mark (U+302E, U+302F) is written after its syllable and drawn at its left, so it moves in front of the syllable, unless its
/// glyph has no width, which means that the font itself draws it over the syllable before it.
/// </para>
/// </remarks>
internal sealed class HangulShaper : ScriptShaper
{
    private static readonly uint s_ljmo = SfntTag.Make("ljmo");
    private static readonly uint s_vjmo = SfntTag.Make("vjmo");
    private static readonly uint s_tjmo = SfntTag.Make("tjmo");

    /// <summary>The mark, in the shaper's data of a glyph, of a jamo that is part of a syllable.</summary>
    private const IndicFlags InSyllable = (IndicFlags)1;

    private HangulShaper()
    {
    }

    /// <summary>Gets the shared Hangul shaper.</summary>
    public static HangulShaper Instance { get; } = new();

    /// <inheritdoc />
    public override MarkAdvances MarkAdvances => MarkAdvances.Keep;

    /// <inheritdoc />
    public override void AddFeatures(FeaturePlanBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddFeature(s_ljmo, FeatureFlags.None);
        builder.AddFeature(s_vjmo, FeatureFlags.None);
        builder.AddFeature(s_tjmo, FeatureFlags.None);
    }

    /// <inheritdoc />
    public override void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        bool any = false;
        foreach (ref readonly GlyphInfo info in buffer.Info)
        {
            any |= IsToneMark(info.CodePoint) || TypeOf(info.CodePoint) is UcdHangulSyllableType.VowelJamo or UcdHangulSyllableType.TrailingJamo;
        }

        if (!any)
        {
            return;
        }

        ReadOnlySpan<GlyphInfo> infos = buffer.Info;
        buffer.ClearOutput();
        while (buffer.Index < infos.Length)
        {
            int start = buffer.Index;
            int length = SyllableLength(infos[start..]);
            int end = start + Math.Max(length, 1);
            bool tone = length > 0 && end < infos.Length && IsToneMark(infos[end].CodePoint) && HasWidth(buffer, face, infos[end].CodePoint);
            if (tone)
            {
                buffer.Index = end;
                buffer.NextGlyph();
                buffer.Index = start;
            }

            if (length > 1)
            {
                WriteSyllable(buffer, face, infos[start..end]);
            }
            else
            {
                buffer.NextGlyph();
            }

            buffer.Index = tone ? end + 1 : end;
        }

        buffer.SwapBuffers();
    }

    /// <inheritdoc />
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(plan);
        uint leading = plan.GetMask(s_ljmo);
        uint vowel = plan.GetMask(s_vjmo);
        uint trailing = plan.GetMask(s_tjmo);
        foreach (ref GlyphInfo info in buffer.Info)
        {
            bool inSyllable = (info.Indic.Flags & InSyllable) != 0;
            info.Mask |= TypeOf(info.CodePoint) switch
            {
                UcdHangulSyllableType.LeadingJamo => leading,
                UcdHangulSyllableType.VowelJamo when inSyllable => vowel,
                UcdHangulSyllableType.TrailingJamo when inSyllable => trailing,
                _ => 0u,
            };
        }
    }

    /// <summary>Gets the length of the syllable at the start of the characters: a precomposed syllable or a leading and a vowel jamo, and a trailing jamo after an open one; 0 when there is none.</summary>
    private static int SyllableLength(ReadOnlySpan<GlyphInfo> infos)
    {
        UcdHangulSyllableType first = TypeOf(infos[0].CodePoint);
        if (first == UcdHangulSyllableType.LVTSyllable)
        {
            return 1;
        }

        int open = first == UcdHangulSyllableType.LVSyllable ? 1
            : first == UcdHangulSyllableType.LeadingJamo && infos.Length > 1 && TypeOf(infos[1].CodePoint) == UcdHangulSyllableType.VowelJamo ? 2 : 0;
        return open > 0 && open < infos.Length && TypeOf(infos[open].CodePoint) == UcdHangulSyllableType.TrailingJamo ? open + 1 : open;
    }

    /// <summary>Writes a syllable of more than one character, an LV syllable at its start as its two jamo when the face has them.</summary>
    private static void WriteSyllable(ShapingBuffer buffer, FontFace face, ReadOnlySpan<GlyphInfo> syllable)
    {
        int first = syllable[0].CodePoint;
        if (TypeOf(first) == UcdHangulSyllableType.LVSyllable)
        {
            // The Unicode Standard section 3.12: S = 0xAC00 + (L * 21 + V) * 28.
            int index = (first - 0xAC00) / 28;
            int leading = 0x1100 + (index / 21);
            int vowel = 0x1161 + (index % 21);
            if (face.TryGetGlyph(leading, out _) && face.TryGetGlyph(vowel, out _) && face.TryGetGlyph(syllable[1].CodePoint, out _) && buffer.CanGrow(1))
            {
                Write(ref buffer.OutputGlyph(0), leading);
                Write(ref buffer.OutputGlyph(0), vowel);
                buffer.SkipGlyph();
            }
            else
            {
                buffer.NextGlyph();
            }

            Write(ref buffer.OutputGlyph(0), syllable[1].CodePoint);
            return;
        }

        foreach (ref readonly GlyphInfo jamo in syllable)
        {
            Write(ref buffer.OutputGlyph(0), jamo.CodePoint);
            buffer.SkipGlyph();
        }

        static void Write(ref GlyphInfo glyph, int codePoint)
        {
            glyph.CodePoint = codePoint;
            glyph.Indic.Flags = InSyllable;
        }
    }

    private static UcdHangulSyllableType TypeOf(int codePoint)
    {
        return UnicodeTables.GetHangulSyllableType(codePoint);
    }

    private static bool IsToneMark(int codePoint)
    {
        return codePoint is 0x302E or 0x302F;
    }

    private static bool HasWidth(ShapingBuffer buffer, FontFace face, int codePoint)
    {
        return face.TryGetGlyph(codePoint, out ushort glyph) && face.GetAdvance(glyph, false, buffer.Coordinates) != 0;
    }
}
