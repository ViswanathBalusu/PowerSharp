// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>What happens with text that a page has but does not show, such as the text layer of a scan (spec 31 FR-IMP-320).</summary>
public enum InvisibleTextPolicy
{
    /// <summary>It is left out.</summary>
    Drop = 0,

    /// <summary>It is imported and stays invisible.</summary>
    KeepTransparent,

    /// <summary>It is imported in black.</summary>
    MakeVisible,
}
