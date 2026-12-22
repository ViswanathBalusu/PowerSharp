// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster;

/// <summary>Tells the callers that build pages what a vision simulation needs from them (FR-RAS-304, T25.09.07).</summary>
public static class RasterSimulation
{
    /// <summary>
    /// Tells whether the page has to be built with <see cref="OutputColorMode.Grayscale"/>: <see cref="VisionSimulation.PowerPointGrayscale"/>
    /// follows the black-and-white settings of the shapes, which a rendered image no longer has. The other simulations change the pixels.
    /// </summary>
    /// <param name="options">The options of the output.</param>
    /// <returns><see langword="true"/> for <see cref="VisionSimulation.PowerPointGrayscale"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static bool RequiresGrayscaleScene(RasterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Simulation == VisionSimulation.PowerPointGrayscale;
    }
}
