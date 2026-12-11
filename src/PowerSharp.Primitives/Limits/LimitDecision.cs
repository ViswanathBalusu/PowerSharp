// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The outcome of <see cref="ResourceBudget.Check"/> for a value that did not make the operation fail (spec 05 section 3.3 and
/// section 6.2, FR-DIA-160). A value that exceeds a limit whose action is <see cref="LimitAction.Fail"/> does not produce a
/// decision: the check throws <c>ResourceLimitExceededException</c> instead.
/// </summary>
public enum LimitDecision
{
    /// <summary>The observed value is at most the limit; the operation goes on unchanged.</summary>
    WithinLimit = 0,

    /// <summary>
    /// The observed value exceeds a limit whose action is <see cref="LimitAction.Clamp"/>. PS0510 was delivered; the caller
    /// reduces the content to the limit, for example by downsampling an image.
    /// </summary>
    Clamp = 1,
}
