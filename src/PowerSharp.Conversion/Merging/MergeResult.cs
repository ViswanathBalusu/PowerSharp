// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>What a merge took of one source (spec 34 section 4.3, FR-LOW-047).</summary>
/// <param name="Name">The name of the section, else of the file without its extension, else the position of the source.</param>
/// <param name="SlideCount">The number of slides that it gave.</param>
/// <param name="ReusedMasters">The number of masters that were in the result and that its slides use. The masters of the first source, on which the result is based, count here.</param>
/// <param name="CopiedMasters">The number of masters that came along.</param>
/// <param name="ReusedLayouts">The number of layouts that were in the result and that its slides use.</param>
/// <param name="CopiedLayouts">The number of layouts that came along.</param>
/// <param name="IsScaled">Whether its slides were scaled to the size of the result.</param>
public sealed record MergeSourceResult(string Name, int SlideCount, int ReusedMasters, int CopiedMasters, int ReusedLayouts, int CopiedLayouts, bool IsScaled);

/// <summary>What a merge did (FR-LOW-047).</summary>
/// <param name="Sources">One entry for each source, in their order.</param>
/// <param name="Output">What was written.</param>
/// <param name="Warnings">What the import of the slides reported: links that lead nowhere now, scaled slides and the like.</param>
public sealed record MergeResult(IReadOnlyList<MergeSourceResult> Sources, ConversionResult Output, IReadOnlyList<Diagnostic> Warnings);
