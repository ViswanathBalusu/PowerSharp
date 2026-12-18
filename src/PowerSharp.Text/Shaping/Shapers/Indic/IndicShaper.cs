// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The Indic shaper (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-173) of Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil,
/// Telugu, Kannada and Malayalam: syllable analysis and reordering (<see cref="IndicReordering"/>) and the features of the Microsoft Indic
/// script development specifications.
/// </summary>
/// <remarks>
/// <para>
/// The features: after <c>ccmp</c> and <c>locl</c>, the basic shaping features <c>nukt</c>, <c>akhn</c>, <c>rphf</c>, <c>rkrf</c>,
/// <c>pref</c>, <c>blwf</c>, <c>abvf</c>, <c>half</c>, <c>pstf</c>, <c>vatu</c> and <c>cjct</c>, each a stage of its own so that each
/// applies to the whole item before the next; <c>rphf</c>, <c>pref</c>, <c>blwf</c>, <c>half</c> and <c>pstf</c> apply to the glyphs
/// initial reordering marks for them. Then final reordering, then the presentation features <c>init</c>, <c>pres</c>, <c>abvs</c>,
/// <c>blws</c>, <c>psts</c> and <c>haln</c> together, then the default features (<c>calt</c> among them); <c>abvm</c> and <c>blwm</c>
/// join the positioning features.
/// </para>
/// <para>
/// The hooks: preparation after normalization (split matras, dotted circles), initial reordering and masks after mapping, and final
/// reordering at the pause after <c>cjct</c>. <c>init</c> is requested but no glyph is marked for it yet; the Bengali word-initial rule
/// belongs to T12.08.04, with the rest of the script-tag behaviours.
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
        builder.AddFeature(IndicFeatureTags.Nukt);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Akhn);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Rphf, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Rkrf);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pref, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Blwf, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Abvf);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Half, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pstf, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Vatu);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Cjct);
        builder.AddGsubPause(IndicReordering.FinalReorder);
        builder.AddFeature(IndicFeatureTags.Init, FeatureFlags.None);
        builder.AddFeature(IndicFeatureTags.Pres);
        builder.AddFeature(IndicFeatureTags.Abvs);
        builder.AddFeature(IndicFeatureTags.Blws);
        builder.AddFeature(IndicFeatureTags.Psts);
        builder.AddFeature(IndicFeatureTags.Haln);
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

    /// <inheritdoc />
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        IndicReordering.InitialReorder(buffer, new IndicFontForms(face, plan), IndicMasks.From(plan));
    }
}
