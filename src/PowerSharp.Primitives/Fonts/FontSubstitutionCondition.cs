// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Fonts;

/// <summary>When a <see cref="FontSubstitutionRule"/> applies (spec 12 section 3.3, FR-LYT-065).</summary>
public enum FontSubstitutionCondition
{
    /// <summary>The rule applies only when no installed, embedded or supplied font has the source family.</summary>
    WhenMissing = 0,

    /// <summary>The rule applies even when a font with the source family exists.</summary>
    Always = 1,
}
