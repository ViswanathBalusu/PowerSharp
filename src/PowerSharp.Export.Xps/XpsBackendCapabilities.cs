// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Backends;

namespace PowerSharp.Export.Xps;

/// <summary>What XPS markup expresses; the rest of the display list becomes raster islands (spec 28 FR-XPS-055).</summary>
internal static class XpsBackendCapabilities
{
    public const BackendCapabilities Value =
        BackendCapabilities.RectGradients | BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links | BackendCapabilities.Isolation;
}
