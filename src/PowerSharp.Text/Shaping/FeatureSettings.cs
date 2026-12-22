// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// What a run asks of the optional features of shaping (chapter 12 sections 3.4 and 6.10.3, FR-LYT-145, FR-LYT-148, FR-LYT-152): the
/// ligature switch, the character spacing, small caps and the kerning threshold of the run. The default value is the plain run: standard
/// ligatures on, no small caps, kerning at every size.
/// </summary>
/// <remarks>
/// <para>
/// The settings only choose which features of the default feature plan (<see cref="FeaturePlan.CreateDefault"/>) are on; the feature
/// plan of the script shaper decides everything else. Vertical alternates need no setting: a vertical item (<see cref="ShapingRequest.Vertical"/>)
/// always has <c>vert</c> and <c>vrt2</c> in its plan and a horizontal item never has them.
/// </para>
/// <list type="bullet">
/// <item><description>Optional ligatures: <see cref="DisableLigatures"/> or a non-zero <see cref="CharacterSpacing"/> turns <c>liga</c>, <c>clig</c>, <c>dlig</c> and <c>hlig</c> off (FR-LYT-148). Required features (<c>rlig</c>, <c>ccmp</c>, <c>locl</c>, <c>calt</c>, the features of the script shaper and the required feature of the language system) stay on.</description></item>
/// <item><description>Small caps: <see cref="SmallCaps"/> turns <c>smcp</c> on in the substitution stage with the standard ligatures (FR-LYT-152). A face without <c>smcp</c> for the item's script and language gets nothing from it, which <see cref="SupportsSmallCaps"/> tells the layout so that it synthesizes the small capitals.</description></item>
/// <item><description>Kerning: <see cref="KerningMinSize"/> is the kerning threshold of the run (chapter 11 <c>a:rPr@kern</c>). <c>kern</c>, in GPOS and in the legacy <c>kern</c> table, applies only when <see cref="IsKerningEnabled"/> says so for the em size of the request.</description></item>
/// </list>
/// </remarks>
public readonly record struct FeatureSettings
{
    private static readonly uint s_clig = SfntTag.Make("clig");
    private static readonly uint s_dlig = SfntTag.Make("dlig");
    private static readonly uint s_hlig = SfntTag.Make("hlig");
    private static readonly uint s_kern = SfntTag.Make("kern");
    private static readonly uint s_liga = SfntTag.Make("liga");
    private static readonly uint s_smcp = SfntTag.Make("smcp");

    /// <summary>Gets a value indicating whether optional ligatures are off for the whole layout (<c>TextLayoutOptions.DisableLigatures</c>, FR-LYT-148).</summary>
    public bool DisableLigatures { get; init; }

    /// <summary>
    /// Gets the character spacing of the run (chapter 11 <c>a:rPr@spc</c>); any value other than zero turns optional ligatures off (FR-LYT-148). The shaper
    /// does not add the spacing to advances: the layout does that after shaping (chapter 12 section 6.11.3).
    /// </summary>
    public Length CharacterSpacing { get; init; }

    /// <summary>Gets a value indicating whether the run asks for small caps, which turns <c>smcp</c> on (FR-LYT-152).</summary>
    public bool SmallCaps { get; init; }

    /// <summary>
    /// Gets the kerning threshold of the run (chapter 11 <c>a:rPr@kern</c>): the smallest em size at which <c>kern</c> applies. <see langword="null"/> means
    /// kerning at every size; zero (or less) means no kerning at any size, as chapter 11 states for <c>a:rPr@kern</c> (FR-LYT-145).
    /// </summary>
    public Length? KerningMinSize { get; init; }

    /// <summary>Gets a value indicating whether optional ligatures (<c>liga</c>, <c>clig</c>, <c>dlig</c>, <c>hlig</c>) are on (FR-LYT-148).</summary>
    public bool AreLigaturesEnabled => !DisableLigatures && CharacterSpacing == Length.Zero;

    /// <summary>Tells whether <c>kern</c> applies at an em size (FR-LYT-145).</summary>
    /// <param name="emSize">The em size in points of the item (<see cref="ShapingRequest.EmSize"/>).</param>
    /// <returns><see langword="true"/> when there is no threshold, or when the threshold is positive and <paramref name="emSize"/> reaches it.</returns>
    public bool IsKerningEnabled(float emSize)
    {
        // The threshold is compared as a float, like the em size: a size of 13.37 pt reaches a threshold of 13.37 pt.
        return KerningMinSize is not { } threshold || (threshold > Length.Zero && emSize >= (float)threshold.ToPoints());
    }

    /// <summary>
    /// Tells whether a face has <c>smcp</c> for a script and language (FR-LYT-152): when it has not, the layout synthesizes small caps
    /// (chapter 12 section 6.21, <c>SmallCapsScale</c>) instead of setting <see cref="SmallCaps"/>.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="script">The script of the item; <see cref="ScriptTag.Unspecified"/> looks at the <c>DFLT</c> script only.</param>
    /// <param name="language">The language of the item.</param>
    /// <returns><see langword="true"/> when the language system the face's GSUB offers for the item has an <c>smcp</c> feature with a lookup.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    public static bool SupportsSmallCaps(FontFace face, ScriptTag script, LanguageSystemTag language)
    {
        ArgumentNullException.ThrowIfNull(face);
        var builder = new FeaturePlanBuilder();
        builder.AddFeature(s_smcp);
        FeaturePlan plan = builder.Build(face, script, language);
        foreach (FeatureStage stage in plan.SubstitutionStages)
        {
            foreach (PlannedLookup lookup in stage.Lookups)
            {
                // The required feature of the language system is in the plan too; only a lookup that smcp brought in counts.
                if (lookup.FeatureTag == s_smcp)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Makes the feature plan of an item: the default plan of its shaper (chapter 12 section 6.10.3) with these settings applied.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="script">The script of the item.</param>
    /// <param name="language">The language of the item.</param>
    /// <param name="direction">The direction of the item.</param>
    /// <param name="vertical"><see langword="true"/> for a vertical run, which adds <c>vert</c> and <c>vrt2</c>.</param>
    /// <param name="emSize">The em size in points, for the kerning threshold.</param>
    /// <param name="shaperFeatures">The features of the script shaper, or <see langword="null"/>.</param>
    /// <returns>The plan.</returns>
    /// <param name="coordinates">The variation instance, which chooses the feature variations.</param>
    internal FeaturePlan CreatePlan(FontFace face, ScriptTag script, LanguageSystemTag language, TextDirection direction, bool vertical, float emSize, Action<FeaturePlanBuilder>? shaperFeatures = null, in VariationCoordinates coordinates = default)
    {
        var builder = new FeaturePlanBuilder();
        FeaturePlan.AddDefaultFeatures(builder, direction, vertical, shaperFeatures, FeaturePlan.HasRequiredVariations(face));
        Apply(builder, emSize);
        return builder.Build(face, script, language, coordinates);
    }

    /// <summary>Applies the settings to a builder that already has the default features: switches features off and small caps on.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="emSize">The em size in points, for the kerning threshold.</param>
    internal void Apply(FeaturePlanBuilder builder, float emSize)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!AreLigaturesEnabled)
        {
            // Only the optional ligature features: the required ones (rlig, ccmp, the script shapers' features) are never listed here, and
            // the required feature of a language system survives DisableFeature by itself.
            builder.DisableFeature(s_liga);
            builder.DisableFeature(s_clig);
            builder.DisableFeature(s_dlig);
            builder.DisableFeature(s_hlig);
        }

        if (!IsKerningEnabled(emSize))
        {
            builder.DisableFeature(s_kern);
        }

        if (SmallCaps)
        {
            // After the default features, so in the last substitution stage, with the standard ligatures.
            builder.AddFeature(s_smcp);
        }
    }
}
