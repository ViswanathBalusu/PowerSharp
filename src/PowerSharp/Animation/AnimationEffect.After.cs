// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

// What comes with an effect and after it (T20.13.01, T20.13.02, FR-ANI-210, FR-ANI-212).
public sealed partial class AnimationEffect
{
    /// <summary>Gets or sets what happens to what was animated when the effect is over. A later change of the time or the trigger of the effect leaves it as it is.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>; <see cref="PowerSharp.Animation.AfterAnimation.None"/> takes it away.</exception>
    /// <exception cref="InvalidOperationException">The effect was removed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public AfterAnimation AfterAnimation
    {
        get => AfterAnimation.Read(Node);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value != AfterAnimation)
            {
                Edit(() => value.Write(Node));
            }
        }
    }

    /// <summary>Gets or sets what the effect does with sound, or <see langword="null"/> for nothing.</summary>
    /// <exception cref="InvalidOperationException">The effect was removed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public EffectSound? Sound
    {
        get => EffectSound.Read(Node);
        set
        {
            if (value is null || value != Sound)
            {
                Edit(() => EffectSound.Write(Node, value));
            }
        }
    }
}
