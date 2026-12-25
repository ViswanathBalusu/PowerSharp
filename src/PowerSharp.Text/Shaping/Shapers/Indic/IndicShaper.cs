// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The Indic shaper (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-173) of Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil,
/// Telugu, Kannada and Malayalam: syllable analysis and reordering (<see cref="IndicReordering"/>) and the features of the Microsoft Indic
/// script development specifications.
/// </summary>
/// <remarks>
/// <para>
/// The features: <c>ccmp</c> and <c>locl</c> first, then initial reordering, then the basic shaping features <c>nukt</c>, <c>akhn</c>,
/// <c>rphf</c>, <c>rkrf</c>, <c>pref</c>, <c>blwf</c>, <c>abvf</c>, <c>half</c>, <c>pstf</c>, <c>vatu</c> and <c>cjct</c>, each a stage of
/// its own so that each applies to the whole item before the next; <c>rphf</c>, <c>pref</c>, <c>blwf</c>, <c>half</c> and <c>pstf</c>
/// apply to the glyphs initial reordering marks for them. Then final reordering, then the presentation features <c>init</c>,
/// <c>pres</c>, <c>abvs</c>, <c>blws</c>, <c>psts</c> and <c>haln</c> together, then the default features (<c>calt</c> among them);
/// <c>abvm</c> and <c>blwm</c> join the positioning features. <c>init</c> applies to the first syllable of each word only
/// (<see cref="MarkWordInitialSyllables"/>). The substitutions of these features do not pass over ZWJ and ZWNJ
/// (<see cref="FeatureFlags.ManualJoiners"/>).
/// </para>
/// <para>
/// The hooks: preparation after normalization (split matras, dotted circles), the <c>init</c> masks after mapping, initial reordering
/// at the pause after <c>ccmp</c> and <c>locl</c>, and final reordering at the pause after <c>cjct</c>.
/// </para>
/// <para>
/// The script tag of the font decides between the two behaviours of the Microsoft specifications (<see cref="IIndicFontForms.IsOldSpec"/>):
/// a font that has the new tags (<c>dev2</c>, <c>bng2</c>, <c>gur2</c>, <c>gjr2</c>, <c>ory2</c>, <c>tml2</c>, <c>tel2</c>, <c>knd2</c>,
/// <c>mlm2</c>) is shaped by the revised specification, in which below-base and post-base forms are the lookups of halant and
/// consonant; a font that has only the old ones (<c>deva</c>, <c>beng</c>, <c>guru</c>, <c>gujr</c>, <c>orya</c>, <c>taml</c>,
/// <c>telu</c>, <c>knda</c>, <c>mlym</c>) by the old one, whose forms are consonant and halant, with the halant kept after its
/// consonant. The same text then gives the same glyphs from fonts of either kind.
/// </para>
/// </remarks>
internal sealed class IndicShaper : ScriptShaper
{
    private static readonly ScriptTag[] s_scripts =
    [
        ScriptTag.FromScript(UnicodeScript.Devanagari), ScriptTag.FromScript(UnicodeScript.Bengali), ScriptTag.FromScript(UnicodeScript.Gurmukhi),
        ScriptTag.FromScript(UnicodeScript.Gujarati), ScriptTag.FromScript(UnicodeScript.Oriya), ScriptTag.FromScript(UnicodeScript.Tamil),
        ScriptTag.FromScript(UnicodeScript.Telugu), ScriptTag.FromScript(UnicodeScript.Kannada), ScriptTag.FromScript(UnicodeScript.Malayalam),
    ];

    private IndicShaper()
    {
    }

    /// <summary>Gets the shared Indic shaper.</summary>
    public static IndicShaper Instance { get; } = new();

    /// <inheritdoc />
    public override MarkAdvances MarkAdvances => MarkAdvances.Keep;

    /// <summary>Tells whether a script is one of the Indic shaper.</summary>
    /// <param name="script">The script.</param>
    /// <returns><see langword="true"/> for the nine scripts of FR-LYT-173.</returns>
    public static bool Handles(ScriptTag script)
    {
        return Array.IndexOf(s_scripts, script) >= 0;
    }

    /// <inheritdoc />
    public override void AddFeatures(FeaturePlanBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Initial reordering follows ccmp and locl (the stage before this one) and precedes the basic shaping features: an empty stage
        // of its own, whose pause reorders the syllables and sets the masks of the features that apply to some glyphs only.
        builder.AddGsubPause(InitialReorder);
        builder.AddFeature(IndicFeatureTags.Nukt, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Akhn, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Rphf, FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Rkrf, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pref, FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Blwf, FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Abvf, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Half, FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pstf, FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Vatu, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Cjct, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddGsubPause(IndicReordering.FinalReorder);
        builder.AddFeature(IndicFeatureTags.Init, FeatureFlags.ManualJoiners);
        builder.AddFeature(IndicFeatureTags.Pres, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddFeature(IndicFeatureTags.Abvs, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddFeature(IndicFeatureTags.Blws, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddFeature(IndicFeatureTags.Psts, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddFeature(IndicFeatureTags.Haln, FeatureFlags.Global | FeatureFlags.ManualJoiners);
        builder.AddFeature(IndicFeatureTags.Abvm);
        builder.AddFeature(IndicFeatureTags.Blwm);
    }

    /// <inheritdoc />
    public override void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        IndicReordering.Prepare(buffer, codePoint => face.TryGetGlyph(codePoint, out _));
    }

    /// <summary>Without the text around the item: the item starts a word.</summary>
    /// <param name="buffer">The mapped buffer.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan.</param>
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(plan);
        MarkWordInitialSyllables(buffer, plan.GetMask(IndicFeatureTags.Init), default);
    }

    /// <summary>Gives the glyphs of the first syllable of every word the mask of <c>init</c>, with the text before the item as context.</summary>
    /// <param name="buffer">The mapped buffer.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan.</param>
    /// <param name="context">The text the item lies in, at <see cref="ShapingBuffer.TextStart"/> for <see cref="ShapingBuffer.TextLength"/> code units.</param>
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan, ReadOnlySpan<char> context)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(plan);
        MarkWordInitialSyllables(buffer, plan.GetMask(IndicFeatureTags.Init), context[..Math.Min(buffer.TextStart, context.Length)]);
    }

    /// <summary>
    /// Gives the glyphs of every syllable that starts a word the mask of <c>init</c> (chapter 12 section 6.10.3: <c>init</c> comes after
    /// the basic shaping features and applies to the first syllable of a word only). A syllable starts a word when the character before it
    /// is not a letter, mark, digit or joiner; the syllable may be a consonant, vowel-based or stand-alone one.
    /// </summary>
    /// <param name="buffer">The mapped buffer, one glyph per character, in logical order.</param>
    /// <param name="mask">The mask of <c>init</c>; 0 when the face has no such feature, which leaves the buffer alone.</param>
    /// <param name="before">The text before the item, which tells whether the first syllable of the item continues a word.</param>
    internal static void MarkWordInitialSyllables(ShapingBuffer buffer, uint mask, ReadOnlySpan<char> before)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (mask == 0)
        {
            return;
        }

        Span<GlyphInfo> infos = buffer.Info;
        IndicCategories.Assign(infos);
        IndicSyllableMachine.FindSyllables(infos);
        bool afterWordCharacter = Rune.DecodeLastFromUtf16(before, out Rune last, out _) == OperationStatus.Done && IsWordCharacter(last.Value);
        int start = 0;
        while (start < infos.Length)
        {
            int end = start + 1;
            while (end < infos.Length && infos[end].Indic.Syllable == infos[start].Indic.Syllable)
            {
                end++;
            }

            if (!afterWordCharacter && infos[start].Indic.SyllableType is IndicSyllableType.Consonant or IndicSyllableType.Vowel or IndicSyllableType.Standalone)
            {
                for (int i = start; i < end; i++)
                {
                    infos[i].Mask |= mask;
                }
            }

            afterWordCharacter = IsWordCharacter(infos[end - 1].CodePoint);
            start = end;
        }
    }

    /// <summary>Tells whether a character belongs to a word: a letter, mark, decimal digit or letter number, or a joiner.</summary>
    private static bool IsWordCharacter(int codePoint)
    {
        return codePoint is 0x200C or 0x200D
            || UnicodeTables.GetGeneralCategory(codePoint) is UcdGeneralCategory.LowercaseLetter or UcdGeneralCategory.ModifierLetter
                or UcdGeneralCategory.OtherLetter or UcdGeneralCategory.TitlecaseLetter or UcdGeneralCategory.UppercaseLetter
                or UcdGeneralCategory.SpacingMark or UcdGeneralCategory.EnclosingMark or UcdGeneralCategory.NonspacingMark
                or UcdGeneralCategory.DecimalNumber or UcdGeneralCategory.LetterNumber;
    }

    /// <summary>The pause after <c>ccmp</c> and <c>locl</c>: initial reordering of every syllable and the masks of the form features.</summary>
    private static void InitialReorder(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        IndicReordering.InitialReorder(buffer, new IndicFontForms(face, plan), IndicMasks.From(plan));
    }
}
