// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps;

/// <summary>The result of an XPS export (spec 28 section 3.3, IR-XPS-003).</summary>
/// <param name="Summary">The page count, the bytes and the diagnostics.</param>
/// <param name="Variant">The variant that was written.</param>
/// <param name="Statistics">What the package holds.</param>
public sealed record XpsExportResult(ExportSummary Summary, XpsVariant Variant, XpsExportStatistics Statistics);

/// <summary>What an XPS package holds.</summary>
/// <param name="FontsEmbedded">The font parts.</param>
/// <param name="FontsOutlined">The fonts drawn as outlines.</param>
/// <param name="Images">The image parts.</param>
/// <param name="ImagesPassedThrough">The images copied without encoding.</param>
/// <param name="RasterIslands">The raster islands.</param>
/// <param name="RasterIslandPixels">The pixels of the raster islands.</param>
/// <param name="LinkElements">The elements that have a link.</param>
/// <param name="OutlineEntries">The entries of the outline.</param>
/// <param name="ResourceDictionaries">The remote resource dictionaries.</param>
public sealed record XpsExportStatistics(int FontsEmbedded, int FontsOutlined, int Images, int ImagesPassedThrough,
    int RasterIslands, long RasterIslandPixels, int LinkElements, int OutlineEntries, int ResourceDictionaries);
