// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Opc;

/// <summary>Whether the target of a relationship is a part of the package or a resource outside it (ECMA-376-2:2021 clause 9.3.2.2).</summary>
public enum TargetMode
{
    /// <summary>The target is a part of the package. This is the default when <c>TargetMode</c> is absent (FR-PKG-152).</summary>
    Internal = 0,

    /// <summary>The target is a resource outside the package, kept as written and never dereferenced by the package layer (FR-PKG-155).</summary>
    External = 1,
}
