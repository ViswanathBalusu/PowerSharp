// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Objects;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering;

/// <summary>
/// The save-time services that this package implements (FR-LYT-265). Assign a set to <see cref="SaveOptions.Layout"/>, so that a save recomputes what depends on
/// layout, such as the autofit values of edited text.
/// </summary>
/// <remarks>
/// A service that is not implemented yet is <see langword="null"/> in the sets, and a save then keeps what the file has. The sets are safe to use from
/// several threads for different presentations.
/// </remarks>
public static class RenderingLayoutServices
{
    /// <summary>Gets the services with the fonts that each presentation was loaded with (<see cref="LoadOptions.Fonts"/>), by default those of the system. The fonts are looked for when a service needs them first.</summary>
    public static LayoutServices Default { get; } = new() { TextFit = new TextFitService(), TableFit = new TableFitService(), FontEmbedding = new FontEmbeddingService(), Thumbnail = new ThumbnailService(), ImageTranscoder = new CompatibilityTranscoder(), SmartArt = new SmartArtLayoutService(), Images = new ImageProcessingService(), ChartSnapshot = new ChartSnapshotService(), ChartReadability = new ChartReadabilityScorer(), MathSnapshot = new MathSnapshotService(), InkSnapshot = new InkSnapshotService() };

    /// <summary>Creates the services with other fonts.</summary>
    /// <param name="fonts">The fonts. The caller disposes of them after the last save.</param>
    /// <returns>The services.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fonts"/> is <see langword="null"/>.</exception>
    public static LayoutServices Create(IFontProvider fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        return new LayoutServices { TextFit = new TextFitService(fonts), TableFit = new TableFitService(fonts), FontEmbedding = new FontEmbeddingService(fonts), Thumbnail = new ThumbnailService(fonts), ImageTranscoder = new CompatibilityTranscoder(), SmartArt = new SmartArtLayoutService(fonts), Images = new ImageProcessingService(fonts), ChartSnapshot = new ChartSnapshotService(fonts), ChartReadability = new ChartReadabilityScorer(fonts), MathSnapshot = new MathSnapshotService(fonts), InkSnapshot = new InkSnapshotService(fonts) };
    }
}
