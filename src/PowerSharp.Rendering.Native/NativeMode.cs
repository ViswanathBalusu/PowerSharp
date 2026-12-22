// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Native;

/// <summary>When the native rendering core is used (spec 26 section 4.4, FR-NAT-098).</summary>
public enum NativeMode
{
    /// <summary>Use the core where the gate of this package version enables it for the platform and CPU.</summary>
    Auto,

    /// <summary>Use the core whenever it loads, whatever the gate says.</summary>
    Prefer,

    /// <summary>Never load the core.</summary>
    Disabled,
}
