// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The fallback that spec 03 section 5.2 prescribes for a construct that needs a capability the backend lacks (FR-DLS-070,
/// FR-DLS-073). The planner only names the rule; the rewriter of T03.08.03 applies it.
/// </summary>
/// <remarks>The numeric values are stable; 0 is not a rule.</remarks>
public enum FallbackRule
{
    /// <summary>
    /// A raster island for the layer subtree, from its <c>PushLayer</c> to its <c>PopLayer</c>: <see cref="BackendCapabilities.Effects"/>,
    /// <see cref="BackendCapabilities.SoftMasks"/> and <see cref="BackendCapabilities.Isolation"/>, and
    /// <see cref="BackendCapabilities.CompositeOperators"/> when an isolated group holds the layer: the island is that group.
    /// </summary>
    LayerIsland = 1,

    /// <summary>
    /// A raster island for the layer subtree and for the backdrop region under it, rendered together
    /// (<see cref="BackendCapabilities.BlendModes"/>, FR-DLS-076, and <see cref="BackendCapabilities.CompositeOperators"/> for a layer
    /// that no isolated group holds, FR-DLS-079).
    /// </summary>
    BackdropIsland = 2,

    /// <summary>
    /// A raster island for the fill only, clipped to the path, with any outline kept vector: <see cref="BackendCapabilities.RectGradients"/>,
    /// <see cref="BackendCapabilities.ShapeGradients"/> and <see cref="BackendCapabilities.SweepGradients"/>. A stroke or a glyph run that is painted with such a paint is reported with this
    /// rule as well; the island then covers the stroked or glyph outline.
    /// </summary>
    FillIsland = 3,

    /// <summary>
    /// The paint is expanded into clipped tile drawing: <see cref="BackendCapabilities.PatternPaint"/>, and (the specification has no row
    /// for it) <see cref="BackendCapabilities.ImageTiling"/>.
    /// </summary>
    TileExpansion = 4,

    /// <summary>A glyph run, or a glyph clip, is replaced by its outlines as filled paths: <see cref="BackendCapabilities.TextAsGlyphs"/>.</summary>
    GlyphOutlines = 5,

    /// <summary>The construct is left out: <see cref="BackendCapabilities.Links"/> and <see cref="BackendCapabilities.StructureTags"/>.</summary>
    Ignore = 6,
}
