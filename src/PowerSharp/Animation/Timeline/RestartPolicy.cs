// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>Whether a node starts again when something that starts it happens once more (FR-ANI-410).</summary>
internal static class RestartPolicy
{
    /// <summary>Gets whether a node may start.</summary>
    /// <param name="restart">What the node declares.</param>
    /// <param name="hasRun">Whether it ran before since its container started.</param>
    /// <param name="isActive">Whether it runs.</param>
    /// <returns>Whether it starts.</returns>
    public static bool Allows(TimeNodeRestart restart, bool hasRun, bool isActive)
    {
        return restart switch
        {
            TimeNodeRestart.Never => !hasRun,
            TimeNodeRestart.WhenNotActive => !isActive,
            _ => true,
        };
    }
}
