// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Effects;

/// <summary>Identifies the sealed record of an <see cref="Effect"/>, one value per effect primitive of spec 03 section 4.5 (FR-DLS-043).</summary>
/// <remarks>The numeric values are stable and follow the order of the effect table of spec 03 section 4.5; they are stored in the binary encoding of the display list.</remarks>
public enum EffectKind
{
    /// <summary>An <see cref="OuterShadowEffect"/>.</summary>
    OuterShadow = 0,

    /// <summary>An <see cref="InnerShadowEffect"/>.</summary>
    InnerShadow = 1,

    /// <summary>A <see cref="GlowEffect"/>.</summary>
    Glow = 2,

    /// <summary>A <see cref="SoftEdgeEffect"/>.</summary>
    SoftEdge = 3,

    /// <summary>A <see cref="ReflectionEffect"/>.</summary>
    Reflection = 4,

    /// <summary>A <see cref="BlurEffect"/>.</summary>
    Blur = 5,

    /// <summary>A <see cref="FillOverlayEffect"/>.</summary>
    FillOverlay = 6,
}
