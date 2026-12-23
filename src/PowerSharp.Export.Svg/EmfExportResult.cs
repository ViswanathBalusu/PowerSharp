// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg;

/// <summary>The result of an EMF export of one page (spec 29 section 3.4).</summary>
/// <param name="Summary">The page count, the bytes and the diagnostics.</param>
/// <param name="EmfPlusRecords">The number of EMF+ records.</param>
/// <param name="GdiRecords">The number of GDI records, without the header, the comments and the end.</param>
/// <param name="RasterIslands">The number of parts that are pictures because records cannot express them.</param>
public sealed record EmfExportResult(ExportSummary Summary, int EmfPlusRecords, int GdiRecords, int RasterIslands);

/// <summary>The result of an EMF export of a deck.</summary>
/// <param name="Summary">The page count, the bytes of all files and the diagnostics.</param>
/// <param name="Files">The relative paths of the written files, in page order.</param>
public sealed record EmfDeckExportResult(ExportSummary Summary, IReadOnlyList<string> Files);
