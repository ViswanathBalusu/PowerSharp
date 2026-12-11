// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// How closely a rasterizer must reproduce the golden image of a conformance scene (T03.12.01, TR-DLS-002, RR-NAT-003): the
/// tolerance class that <c>tests/scenes/scenes.json</c> gives each scene.
/// </summary>
public enum ConformanceTolerance
{
    /// <summary>
    /// The parity tolerance of spec 03 section 7: at least 99.9% of the pixels differ by at most 2/255 per channel, no pixel by more than
    /// 16/255, and the SSIM is at least 0.995. In the manifest: <c>parity</c>.
    /// </summary>
    Parity,

    /// <summary>
    /// Byte-identical output on every rasterizer: the scene uses only constructs whose result does not depend on how a rasterizer
    /// rounds (axis-aligned fills with opaque colors, for example). In the manifest: <c>integer-exact</c>.
    /// </summary>
    IntegerExact,
}
