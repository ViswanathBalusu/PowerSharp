// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents.TestKit;

/// <summary>Counts instead of drawing random bits, so that a test sees the same IDs in every run. The first ID is 1, whatever its kind.</summary>
public sealed class FixedIdSource : IIdSource
{
    private long _last;

    /// <inheritdoc/>
    public UInt128 NextValue(EntityKind kind)
    {
        return (UInt128)Interlocked.Increment(ref _last);
    }
}
