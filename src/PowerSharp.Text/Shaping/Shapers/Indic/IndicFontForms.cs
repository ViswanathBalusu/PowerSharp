// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Shaping;

/// <summary>The feature tags of the Indic shaper (OpenType feature registry; Microsoft Indic script development specifications).</summary>
internal static class IndicFeatureTags
{
    /// <summary><c>nukt</c>: nukta forms.</summary>
    public static readonly uint Nukt = SfntTag.Make("nukt");

    /// <summary><c>akhn</c>: akhand ligatures.</summary>
    public static readonly uint Akhn = SfntTag.Make("akhn");

    /// <summary><c>rphf</c>: reph form.</summary>
    public static readonly uint Rphf = SfntTag.Make("rphf");

    /// <summary><c>rkrf</c>: rakar forms.</summary>
    public static readonly uint Rkrf = SfntTag.Make("rkrf");

    /// <summary><c>pref</c>: pre-base forms.</summary>
    public static readonly uint Pref = SfntTag.Make("pref");

    /// <summary><c>blwf</c>: below-base forms.</summary>
    public static readonly uint Blwf = SfntTag.Make("blwf");

    /// <summary><c>abvf</c>: above-base forms.</summary>
    public static readonly uint Abvf = SfntTag.Make("abvf");

    /// <summary><c>half</c>: half forms.</summary>
    public static readonly uint Half = SfntTag.Make("half");

    /// <summary><c>pstf</c>: post-base forms.</summary>
    public static readonly uint Pstf = SfntTag.Make("pstf");

    /// <summary><c>vatu</c>: vattu variants.</summary>
    public static readonly uint Vatu = SfntTag.Make("vatu");

    /// <summary><c>cjct</c>: conjunct forms.</summary>
    public static readonly uint Cjct = SfntTag.Make("cjct");

    /// <summary><c>init</c>: initial forms.</summary>
    public static readonly uint Init = SfntTag.Make("init");

    /// <summary><c>pres</c>: pre-base substitutions.</summary>
    public static readonly uint Pres = SfntTag.Make("pres");

    /// <summary><c>abvs</c>: above-base substitutions.</summary>
    public static readonly uint Abvs = SfntTag.Make("abvs");

    /// <summary><c>blws</c>: below-base substitutions.</summary>
    public static readonly uint Blws = SfntTag.Make("blws");

    /// <summary><c>psts</c>: post-base substitutions.</summary>
    public static readonly uint Psts = SfntTag.Make("psts");

    /// <summary><c>haln</c>: halant forms.</summary>
    public static readonly uint Haln = SfntTag.Make("haln");

    /// <summary><c>abvm</c>: above-base mark positioning.</summary>
    public static readonly uint Abvm = SfntTag.Make("abvm");

    /// <summary><c>blwm</c>: below-base mark positioning.</summary>
    public static readonly uint Blwm = SfntTag.Make("blwm");
}

/// <summary>What the Indic reordering asks of a face: glyphs, and whether a consonant has a form (chapter 12 FR-LYT-173).</summary>
internal interface IIndicFontForms
{
    /// <summary>
    /// Gets whether the face uses the old (2005 and earlier) Indic behaviour: its script tag is <c>deva</c>, <c>beng</c> and the like
    /// rather than <c>dev2</c>, <c>bng2</c>, and a halant before a below-base or post-base consonant stands after it.
    /// </summary>
    bool IsOldSpec { get; }

    /// <summary>
    /// Tells whether a feature of the face turns two glyphs into one glyph, with no other glyph as context: the test of the Microsoft
    /// specifications for the reph, half, pre-base, below-base and post-base form of a consonant (consonant and halant, or halant and
    /// consonant). <c>locl</c> applies first.
    /// </summary>
    /// <param name="feature">The feature tag.</param>
    /// <param name="first">The first glyph.</param>
    /// <param name="second">The second glyph.</param>
    /// <returns><see langword="true"/> when the two glyphs form one.</returns>
    bool HasForm(uint feature, ushort first, ushort second);

    /// <summary>Tells whether a feature of the face turns three glyphs into one glyph, as <see cref="HasForm(uint, ushort, ushort)"/> does for two.</summary>
    /// <param name="feature">The feature tag.</param>
    /// <param name="first">The first glyph.</param>
    /// <param name="second">The second glyph.</param>
    /// <param name="third">The third glyph.</param>
    /// <returns><see langword="true"/> when the three glyphs form one.</returns>
    bool HasForm(uint feature, ushort first, ushort second, ushort third)
    {
        return false;
    }
}

/// <summary>
/// The forms of a face, found by applying the lookups of a resolved <see cref="FeaturePlan"/> to two glyphs (chapter 12 FR-LYT-173).
/// One instance serves one shaping call; it remembers its answers.
/// </summary>
internal sealed class IndicFontForms : IIndicFontForms
{
    private static readonly uint[] s_oldScriptTags =
    [
        SfntTag.Make("deva"), SfntTag.Make("beng"), SfntTag.Make("guru"), SfntTag.Make("gujr"), SfntTag.Make("orya"),
        SfntTag.Make("taml"), SfntTag.Make("telu"), SfntTag.Make("knda"), SfntTag.Make("mlym"),
    ];

    private readonly FontFace _face;
    private readonly FeaturePlan _plan;
    private readonly Dictionary<(uint Feature, ushort First, ushort Second, ushort Third), bool> _cache = [];

    /// <summary>Initializes the forms of a face under a plan.</summary>
    /// <param name="face">The face.</param>
    /// <param name="plan">The plan, which names the language system and the lookups of each feature.</param>
    public IndicFontForms(FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        _face = face;
        _plan = plan;
        IsOldSpec = Array.IndexOf(s_oldScriptTags, plan.Gsub.ScriptTag) >= 0;
    }

    /// <inheritdoc />
    public bool IsOldSpec { get; }

    /// <inheritdoc />
    public bool HasForm(uint feature, ushort first, ushort second)
    {
        return FormsOne(feature, first, second, 0);
    }

    /// <inheritdoc />
    public bool HasForm(uint feature, ushort first, ushort second, ushort third)
    {
        return third != 0 && FormsOne(feature, first, second, third);
    }

    /// <summary>Applies the lookups of a feature to two glyphs, or to three when <paramref name="third"/> is not 0.</summary>
    private bool FormsOne(uint feature, ushort first, ushort second, ushort third)
    {
        if (_face.Gsub is not { } gsub || first == 0 || second == 0)
        {
            return false;
        }

        if (_cache.TryGetValue((feature, first, second, third), out bool known))
        {
            return known;
        }

        List<PlannedLookup> locl = [];
        List<PlannedLookup> lookups = [];
        foreach (FeatureStage stage in _plan.SubstitutionStages)
        {
            foreach (PlannedLookup lookup in stage.Lookups)
            {
                if (lookup.FeatureTag == FeatureTags.Locl)
                {
                    locl.Add(lookup with { Mask = FeaturePlan.GlobalMask });
                }
                else if (lookup.FeatureTag == feature)
                {
                    lookups.Add(lookup with { Mask = FeaturePlan.GlobalMask });
                }
            }
        }

        bool result = false;
        if (lookups.Count > 0)
        {
            ReadOnlySpan<ushort> glyphs = [first, second, third];
            glyphs = third == 0 ? glyphs[..2] : glyphs;
            var buffer = new ShapingBuffer(0, glyphs.Length, TextDirection.LeftToRight, false);
            for (int i = 0; i < glyphs.Length; i++)
            {
                buffer.TryAdd(0, i);
                buffer.Info[i].GlyphId = glyphs[i];
                buffer.Info[i].Mask = FeaturePlan.GlobalMask;
            }

            GsubApplier.SetGlyphClasses(buffer, _face.Gdef);
            var applier = new GsubApplier(buffer, gsub, _face.Gdef);
            applier.ApplyStage(new FeatureStage(0, locl));
            applier.ApplyStage(new FeatureStage(1, lookups));
            result = buffer.Count == 1 && !buffer.LimitExceeded;
        }

        _cache[(feature, first, second, third)] = result;
        return result;
    }
}
