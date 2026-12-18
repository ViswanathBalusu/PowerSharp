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
/// syllable, and decomposes a precomposed syllable the face lacks into its jamo. This shaper handles the jamo that are left: those the
/// face has no syllable for, such as the trailing consonant after an LV syllable when the face has LV syllables only, and old Hangul
/// jamo, which no precomposed syllable stands for.
/// </para>
/// <para>
/// Each jamo gets the mask of the feature of its Hangul_Syllable_Type: <c>ljmo</c> for a Leading_Jamo (U+1100 to U+115F, U+A960 to
/// U+A97C), <c>vjmo</c> for a Vowel_Jamo (U+1160 to U+11A7, U+D7B0 to U+D7C6) and <c>tjmo</c> for a Trailing_Jamo (U+11A8 to U+11FF,
/// U+D7CB to U+D7FB), so a lookup of a feature never touches the jamo of another class, whatever glyphs they share. The three features
/// are in the shaper's stage of the plan, after <c>ccmp</c> and <c>locl</c> and before <c>rlig</c>, <c>rclt</c>, <c>calt</c>, <c>clig</c> and
/// <c>liga</c>. The shaper serves the scripts Hangul and Korean (<c>Kore</c>).
/// </para>
/// </remarks>
internal sealed class HangulShaper : ScriptShaper
{
    private static readonly uint s_ljmo = SfntTag.Make("ljmo");
    private static readonly uint s_vjmo = SfntTag.Make("vjmo");
    private static readonly uint s_tjmo = SfntTag.Make("tjmo");

    private HangulShaper()
    {
    }

    /// <summary>Gets the shared Hangul shaper.</summary>
    public static HangulShaper Instance { get; } = new();

    /// <inheritdoc />
    public override void AddFeatures(FeaturePlanBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddFeature(s_ljmo, FeatureFlags.None);
        builder.AddFeature(s_vjmo, FeatureFlags.None);
        builder.AddFeature(s_tjmo, FeatureFlags.None);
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
            info.Mask |= UnicodeTables.GetHangulSyllableType(info.CodePoint) switch
            {
                UcdHangulSyllableType.LeadingJamo => leading,
                UcdHangulSyllableType.VowelJamo => vowel,
                UcdHangulSyllableType.TrailingJamo => trailing,
                _ => 0u,
            };
        }
    }
}
