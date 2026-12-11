// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// What an operation does when an observed value exceeds a limit (spec 05 section 3.3 and section 8.1, FR-DIA-135). The catalog
/// lists the actions that each limit allows and its default; <see cref="ResourceLimits.ActionOverrides"/> switches a limit that
/// allows both between them.
/// </summary>
public enum LimitAction
{
    /// <summary>The operation fails with a <c>ResourceLimitExceededException</c> (PS0511).</summary>
    Fail = 0,

    /// <summary>The operation reduces the value to the limit, for example by downsampling an image, and reports PS0510.</summary>
    Clamp = 1,
}
