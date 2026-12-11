// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats;

/// <summary>
/// The codes that the format plumbing of <see cref="Presentation"/> puts on the exceptions it throws (FR-DIA-110): no reader or writer for
/// a format, an extension that names no format, and a reader or writer that has not landed yet.
/// </summary>
/// <remarks>
/// The registry (<c>eng/diagnostics/registry.json</c>) has no code made for these failures yet. Until chapters 06 and 21 register
/// dedicated ones, the plumbing uses the registered operation errors that are closest in meaning: PSA3102 (source invalid or unsupported)
/// when a source is read, and PSA2102 (option not valid for the target format) when a presentation is written. Replace them here, in one
/// place, when the dedicated codes exist.
/// </remarks>
internal static class FormatErrorCodes
{
    /// <summary>The code of a read-side failure: no reader, an extension that names no format on load or inspect, a reader that has not landed.</summary>
    internal static readonly DiagnosticCode Read = DiagnosticCode.Parse("PSA3102", CultureInfo.InvariantCulture);

    /// <summary>The code of a write-side failure: no writer, an extension that names no format on save, a writer that has not landed.</summary>
    internal static readonly DiagnosticCode Write = DiagnosticCode.Parse("PSA2102", CultureInfo.InvariantCulture);
}
