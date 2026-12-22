// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg;

/// <summary>The result of an SVG export of one page (spec 29 section 3.3, IR-SVG-004).</summary>
/// <param name="Summary">The page count, the bytes and the diagnostics.</param>
/// <param name="Id">The ID of the group of an exported shape; <see langword="null"/> for a slide.</param>
/// <param name="Statistics">What the document holds.</param>
public sealed record SvgExportResult(ExportSummary Summary, string? Id, SvgExportStatistics Statistics);

/// <summary>The result of an SVG export of a deck.</summary>
/// <param name="Summary">The page count, the bytes of all files and the diagnostics.</param>
/// <param name="Files">The relative paths of the written files, in page order.</param>
public sealed record SvgDeckExportResult(ExportSummary Summary, IReadOnlyList<string> Files);

/// <summary>What an exported SVG document holds.</summary>
/// <param name="Elements">The XML elements.</param>
/// <param name="Gradients">The linear and radial gradient elements.</param>
/// <param name="Filters">The filter elements.</param>
/// <param name="RasterIslands">The raster islands.</param>
/// <param name="ImagesEmbedded">The images inside the document.</param>
/// <param name="ImagesExternal">The images saved as files.</param>
/// <param name="FontsEmbedded">The embedded fonts.</param>
/// <param name="OutlinedRuns">The text runs written as outlines.</param>
/// <param name="EventHandlersWritten">The event attributes written.</param>
/// <param name="EventHandlersDropped">The event attributes dropped because they were not allowed.</param>
public sealed record SvgExportStatistics(int Elements, int Gradients, int Filters, int RasterIslands, int ImagesEmbedded,
    int ImagesExternal, int FontsEmbedded, int OutlinedRuns, int EventHandlersWritten, int EventHandlersDropped);
