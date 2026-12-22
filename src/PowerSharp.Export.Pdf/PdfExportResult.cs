// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf;

/// <summary>What a PDF export wrote (spec 27 section 3.4, IR-PDF-005).</summary>
/// <param name="Summary">The number of pages, the size and the diagnostics.</param>
/// <param name="Compliance">The version and the standards of the file, after the changes that were reported as <c>PS2702</c>.</param>
/// <param name="FileId">The 16 bytes of the file identifier.</param>
/// <param name="Statistics">What the file contains.</param>
public sealed record PdfExportResult(ExportSummary Summary, PdfCompliance Compliance, ReadOnlyMemory<byte> FileId, PdfExportStatistics Statistics);

/// <summary>Counts of what a PDF file contains (spec 27 section 3.4).</summary>
/// <param name="FontsSubset">The fonts that are embedded with the glyphs that the document shows.</param>
/// <param name="FontsFull">The fonts that are embedded in full.</param>
/// <param name="FontsOutlined">The fonts whose text is drawn as outlines.</param>
/// <param name="FontsNotEmbedded">The fonts that are only named.</param>
/// <param name="ImagesPassedThrough">The images that are embedded unchanged.</param>
/// <param name="ImagesFlate">The images that are encoded without loss.</param>
/// <param name="ImagesJpeg">The images that are encoded as JPEG.</param>
/// <param name="ImagesDownsampled">The images that have fewer pixels than their source.</param>
/// <param name="RasterIslands">The parts of pages that are drawn as pixels.</param>
/// <param name="RasterIslandPixels">The pixels of those parts.</param>
/// <param name="FormXObjects">The drawings that are written once and used several times.</param>
/// <param name="LinkAnnotations">The links.</param>
/// <param name="OutlineItems">The entries of the outline.</param>
/// <param name="StructureElements">The elements of the structure for assistive technology.</param>
/// <param name="EmbeddedFiles">The embedded files.</param>
public sealed record PdfExportStatistics(
    int FontsSubset,
    int FontsFull,
    int FontsOutlined,
    int FontsNotEmbedded,
    int ImagesPassedThrough,
    int ImagesFlate,
    int ImagesJpeg,
    int ImagesDownsampled,
    int RasterIslands,
    long RasterIslandPixels,
    int FormXObjects,
    int LinkAnnotations,
    int OutlineItems,
    int StructureElements,
    int EmbeddedFiles);
