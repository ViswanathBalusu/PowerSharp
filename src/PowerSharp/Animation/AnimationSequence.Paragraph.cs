// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// Effects of one paragraph (T20.12.01, FR-ANI-144).
#pragma warning disable RS0026 // The overloads of spec 20 section 3.6 differ in the type of the first arguments; the options are optional in each.
public abstract partial class AnimationSequence
{
    /// <summary>
    /// Adds an effect of one paragraph at the end. It has a group and a build entry of its own; to give each paragraph of a shape an effect, add one to the shape and choose its
    /// <see cref="AnimationEffect.TextBuild"/>.
    /// </summary>
    /// <param name="paragraph">The paragraph; it is in the text of a shape.</param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts it.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentException">The paragraph is empty or not in a shape of the page, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public AnimationEffect AddEffect(Paragraph paragraph, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (paragraph.Body is not { Parent: AutoShape shape } body || !IsOnPage(shape))
        {
            throw new ArgumentException("The paragraph is not in the text of a shape on the page of the timing.", nameof(paragraph));
        }

        if (AgentText.GetLength(paragraph) == 0)
        {
            throw new ArgumentException("The paragraph " + body.IndexOf(paragraph).ToString(CultureInfo.InvariantCulture) + " has no text that could be animated.", nameof(paragraph));
        }

        uint index = (uint)body.IndexOf(paragraph);
        return Insert(null, shape, new ParagraphRangeSubTarget(index, index), preset, trigger, options);
    }
}
