// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The constructs a backend can express natively (spec 03 section 5, FR-DLS-070). A backend declares the flags it supports in
/// <see cref="IDisplayListBackend.Capabilities"/>; the shared planner rewrites everything else (spec 03 section 5.2).
/// </summary>
/// <remarks>
/// The numeric values are stable and follow the order of the specification. A flag that is not set means the backend must never
/// receive the construct: it gets the fallback of spec 03 section 5.2 instead (a raster island, an expansion, or removal).
/// </remarks>
[Flags]
public enum BackendCapabilities
{
    /// <summary>The backend supports none of the optional constructs; it draws plain fills, strokes, images and clips.</summary>
    None = 0,

    /// <summary>Layers with a blend mode other than <c>Normal</c>.</summary>
    BlendModes = 1,

    /// <summary>Layers with an alpha or luminosity soft mask.</summary>
    SoftMasks = 2,

    /// <summary>Layers with an effect stack (shadows, glow, soft edge, reflection, blur, fill overlay).</summary>
    Effects = 4,

    /// <summary>Rectangular gradient fills (<c>RectGradientPaint</c>).</summary>
    RectGradients = 8,

    /// <summary>Shape-following gradient fills (<c>ShapeGradientPaint</c>).</summary>
    ShapeGradients = 16,

    /// <summary>Pattern paints (<c>PatternPaint</c>).</summary>
    PatternPaint = 32,

    /// <summary>Tiled image paints (<c>ImagePaint</c> with a tile mode other than none).</summary>
    ImageTiling = 64,

    /// <summary>Glyph runs drawn as text; without it the glyph outlines are drawn as filled paths.</summary>
    TextAsGlyphs = 128,

    /// <summary>Link regions (<c>Link</c> commands).</summary>
    Links = 256,

    /// <summary>Logical structure tags and artifacts (<c>BeginTag</c>, <c>BeginArtifact</c>).</summary>
    StructureTags = 512,

    /// <summary>Isolated groups (<c>LayerParams.Isolated</c>).</summary>
    Isolation = 1024,

    /// <summary>Sweep-gradient fills (<c>SweepGradientPaint</c>, FR-DLS-038, FR-DLS-079).</summary>
    SweepGradients = 2048,

    /// <summary>Layer composite operators other than source-over (<c>LayerParams.Composite</c>, FR-DLS-047, FR-DLS-079).</summary>
    CompositeOperators = 4096,
}
