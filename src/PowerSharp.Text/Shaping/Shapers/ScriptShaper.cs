// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>What positioning does with the advances of the glyphs whose class is mark.</summary>
internal enum MarkAdvances
{
    /// <summary>They become zero after the positioning features.</summary>
    ZeroAfterPositioning,

    /// <summary>The advances of <c>hmtx</c> become zero before the positioning features, whose adjustments of them stay.</summary>
    ZeroBeforePositioning,

    /// <summary>They stay: the marks of the script are spacing ones among others (matras), whose glyphs have the advance they need.</summary>
    Keep,
}

/// <summary>
/// The script-specific part of shaping (chapter 12 sections 6.10.1, steps 1 and 4, and 6.10.2): the features a script adds to the
/// feature plan, and the changes it makes to the buffer before substitution. <see cref="TextShaper"/> asks <see cref="For"/> for the
/// shaper of the item's script and calls its hooks at the stages of section 6.10.1; a script without a dedicated shaper gets
/// <see cref="Default"/>, which changes nothing.
/// </summary>
/// <remarks>
/// A shaper is stateless: one instance serves every item of its scripts, from any thread.
/// </remarks>
internal abstract class ScriptShaper
{
    /// <summary>Gets what positioning does with the advances of the glyphs whose class is mark (chapter 12 section 6.10.1, step 6).</summary>
    public virtual MarkAdvances MarkAdvances => MarkAdvances.ZeroAfterPositioning;

    private static readonly ScriptTag s_hangul = ScriptTag.FromScript(UnicodeScript.Hangul);
    private static readonly ScriptTag s_korean = ScriptTag.Parse("Kore");
    private static readonly ScriptTag s_thai = ScriptTag.FromScript(UnicodeScript.Thai);
    private static readonly ScriptTag s_lao = ScriptTag.FromScript(UnicodeScript.Lao);

    /// <summary>Gets the shaper of every script without a dedicated one: the default shaper of section 6.10.3.</summary>
    public static ScriptShaper Default { get; } = new DefaultShaper();

    /// <summary>Chooses the shaper of an item (chapter 12 section 6.10.2).</summary>
    /// <param name="script">The script of the item.</param>
    /// <returns>The shaper of the script, or <see cref="Default"/>.</returns>
    public static ScriptShaper For(ScriptTag script)
    {
        if (script == s_hangul || script == s_korean)
        {
            return HangulShaper.Instance;
        }

        if (script == s_thai || script == s_lao)
        {
            return ThaiShaper.Instance;
        }

        if (ArabicShaper.Handles(script))
        {
            return ArabicShaper.Instance;
        }

        if (HebrewShaper.Handles(script))
        {
            return HebrewShaper.Instance;
        }

        if (IndicShaper.Handles(script))
        {
            return IndicShaper.Instance;
        }

        if (KhmerShaper.Handles(script))
        {
            return KhmerShaper.Instance;
        }

        if (MyanmarShaper.Handles(script))
        {
            return MyanmarShaper.Instance;
        }

        if (UseShaper.Handles(script))
        {
            return UseShaper.Instance;
        }

        return Default;
    }

    /// <summary>Adds the features of the script to the plan, between the first and the last GSUB stage (<see cref="FeaturePlan.AddDefaultFeatures"/>).</summary>
    /// <param name="builder">The builder, with the default features of the first stage added.</param>
    public virtual void AddFeatures(FeaturePlanBuilder builder)
    {
    }

    /// <summary>
    /// Changes the buffer after normalization and before the characters are mapped to glyphs: the glyphs of the buffer are still only
    /// characters (<see cref="GlyphInfo.CodePoint"/> and <see cref="GlyphInfo.Cluster"/>), so a shaper decides on the characters the
    /// face maps (<see cref="FontFace.TryGetGlyph(int, out ushort)"/>) and may insert, remove and reorder entries through a
    /// substitution pass of the buffer (<see cref="ShapingBuffer.ClearOutput"/>).
    /// </summary>
    /// <param name="buffer">The buffer, in logical order.</param>
    /// <param name="face">The face.</param>
    public virtual void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
    }

    /// <summary>
    /// Gives glyphs the masks of the features that apply to some glyphs only; runs after mapping and mirroring, when every glyph has the
    /// global mask (<see cref="FeaturePlan.GlobalMask"/>), and before substitution.
    /// </summary>
    /// <param name="buffer">The mapped buffer.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan of the item, whose <see cref="FeaturePlan.GetMask"/> gives the masks.</param>
    public virtual void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
    }

    /// <summary>
    /// Gives glyphs the masks of the features that apply to some glyphs only, as <see cref="SetupMasks(ShapingBuffer, FontFace, FeaturePlan)"/>,
    /// for a shaper that looks at the text around the item, as the Arabic joining analysis does; the default calls that overload.
    /// </summary>
    /// <param name="buffer">The mapped buffer.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan of the item.</param>
    /// <param name="context">The text the item lies in: the item is <see cref="ShapingBuffer.TextLength"/> code units of it from <see cref="ShapingBuffer.TextStart"/>.</param>
    public virtual void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan, ReadOnlySpan<char> context)
    {
        SetupMasks(buffer, face, plan);
    }

    /// <summary>The shaper of scripts without a dedicated one.</summary>
    private sealed class DefaultShaper : ScriptShaper
    {
    }
}
