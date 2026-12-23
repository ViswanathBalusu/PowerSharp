// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

// Text that comes in by word or by letter (T20.12.03, FR-ANI-192).
public sealed partial class AnimationEffect
{
    /// <summary>Gets or sets how the text of the effect comes in: by word, by letter, or all at once for <see langword="null"/>. The effects behind it start later or earlier by what that takes.</summary>
    /// <exception cref="InvalidOperationException">The effect was removed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public TextIteration? TextIteration
    {
        get => Node.Timing.Iterate;
        set
        {
            if (value != Node.Timing.Iterate)
            {
                Edit(() => Node.Timing.Iterate = value);
            }
        }
    }
}
