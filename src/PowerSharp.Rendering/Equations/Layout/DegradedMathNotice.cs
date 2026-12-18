// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// The once-per-render latch of PS1906, "No font with a MATH table available; degraded layout used" (chapter 19 section 6.7,
/// FR-MTH-181; T19.12.03). The layout engine owns one for the render it runs; every use of the degraded layout (the
/// <see cref="DegradedMathGlyphSource"/> and the engine itself) reports through it, and only the first report of a render reaches
/// the reporter.
/// </summary>
/// <remarks>The latch is thread-safe; the first caller to ask wins, whatever the thread.</remarks>
internal sealed class DegradedMathNotice
{
    private readonly DiagnosticsReporter? _reporter;
    private int _reported;

    /// <summary>Initializes a latch for a render.</summary>
    /// <param name="reporter">The reporter of the render, or <see langword="null"/> when the render reports nothing.</param>
    public DegradedMathNotice(DiagnosticsReporter? reporter)
    {
        _reporter = reporter;
    }

    /// <summary>Gets a value indicating whether the degraded layout was reported (or, without a reporter, noted).</summary>
    public bool IsReported => Volatile.Read(ref _reported) != 0;

    /// <summary>Notes that the degraded layout is in use and reports PS1906 on the first call.</summary>
    /// <returns><see langword="true"/> for the call that reported (the first one); <see langword="false"/> for every later call.</returns>
    public bool Report()
    {
        if (Volatile.Read(ref _reported) != 0 || Interlocked.Exchange(ref _reported, 1) != 0)
        {
            return false;
        }

        DiagnosticsReporter? reporter = _reporter;
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.NoFontWithMATHTableAvailable;
        if (reporter is not null && reporter.IsEnabled(descriptor))
        {
            reporter.Report(descriptor, deduplicationKey: "Math.Degraded");
        }

        return true;
    }
}
