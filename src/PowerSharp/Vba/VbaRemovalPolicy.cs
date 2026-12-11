// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>What saving a presentation that has a VBA project does when the target format cannot hold macros (FR-VBA-100).</summary>
public enum VbaRemovalPolicy
{
    /// <summary>Drop the project, its parts and the macro actions, and report <c>PS3306</c> once. This is the default.</summary>
    RemoveWithWarning = 0,

    /// <summary>Raise <c>FeatureNotSupportedException</c> before any output is written.</summary>
    Fail = 1,
}
