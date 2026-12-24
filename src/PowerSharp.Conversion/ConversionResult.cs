// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>What a conversion wrote (spec 34 section 3.2, FR-LOW-030).</summary>
/// <param name="Outputs">The full paths of the files, in the order in which they were written; for a stream one entry, <c>stream</c>.</param>
/// <param name="PageCount">The number of pages, slides or images.</param>
/// <param name="Elapsed">How long it took.</param>
/// <param name="Diagnostics">What was reported during the conversion.</param>
public sealed record ConversionResult(IReadOnlyList<string> Outputs, int PageCount, TimeSpan Elapsed, DiagnosticSummary Diagnostics);
