// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// How a sensitivity label came to be assigned: the <c>method</c> attribute of <c>clbl:label</c> (spec 32 section 3.3, FR-SEC-181).
/// </summary>
public enum LabelAssignmentMethod
{
    /// <summary>The label was assigned by a person or by a default policy (<c>Standard</c>).</summary>
    Standard,

    /// <summary>The label was assigned by an automated or an administrator rule (<c>Privileged</c>).</summary>
    Privileged,
}
