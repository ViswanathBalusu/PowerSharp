// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>How the time of a transition becomes the progress of what is seen (FR-ANI-503).</summary>
internal static class TransitionEasing
{
    /// <summary>Gets the eased progress of a kind. The curves were read from exported videos (section 6.10 of the chapter).</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="progress">The part of the time from 0 to 1.</param>
    /// <returns>The eased progress; kinds that are not named have that of the time.</returns>
    internal static double Ease(TransitionKind kind, double progress)
    {
        return kind switch
        {
            TransitionKind.Fade => SmoothStep(progress),
            TransitionKind.Push => Accelerate(progress),
            TransitionKind.Cover => Sigmoid(progress, 0.5, 12.5),
            TransitionKind.Pull => Sigmoid(progress, 0.5, 11),
            _ => progress,
        };
    }

    /// <summary>Gets a progress that gains speed evenly in the first half and loses it evenly in the second.</summary>
    internal static double Accelerate(double progress)
    {
        double p = System.Math.Clamp(progress, 0, 1);
        return p < 0.5 ? 2 * p * p : 1 - (2 * (1 - p) * (1 - p));
    }

    /// <summary>Gets a progress along a logistic curve that is stretched to start at 0 and end at 1.</summary>
    /// <param name="progress">The progress of the time.</param>
    /// <param name="center">When it is fastest.</param>
    /// <param name="slope">How fast it is there.</param>
    /// <returns>The eased progress.</returns>
    internal static double Sigmoid(double progress, double center, double slope)
    {
        double start = Logistic(0);
        return (Logistic(System.Math.Clamp(progress, 0, 1)) - start) / (Logistic(1) - start);

        double Logistic(double p)
        {
            return 1 / (1 + DeterministicMath.Exp((center - p) * slope));
        }
    }

    /// <summary>Gets 3p² − 2p³.</summary>
    /// <param name="progress">The progress.</param>
    /// <returns>The eased progress; it is 0 before 0 and 1 after 1.</returns>
    internal static double SmoothStep(double progress)
    {
        double p = System.Math.Clamp(progress, 0, 1);
        return p * p * (3 - (2 * p));
    }

    /// <summary>Gets the progress of a part that begins later or ends sooner than the whole.</summary>
    /// <param name="progress">The progress of the whole.</param>
    /// <param name="start">When the part begins.</param>
    /// <param name="length">How long it takes.</param>
    /// <returns>The progress of the part from 0 to 1.</returns>
    internal static double Part(double progress, double start, double length)
    {
        return System.Math.Clamp((progress - start) / length, 0, 1);
    }
}
