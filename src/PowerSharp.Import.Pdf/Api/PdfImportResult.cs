// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf;

/// <summary>What an import of PDF pages made.</summary>
/// <param name="Slides">The new slides in the order of the selected pages.</param>
/// <param name="Report">The report, with a unit for each slide.</param>
public sealed record PdfImportResult(IReadOnlyList<Slide> Slides, ImportReport Report);
