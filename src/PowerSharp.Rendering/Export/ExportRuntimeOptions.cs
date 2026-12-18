// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// The settings of one export run that do not change what the output looks like: where diagnostics and progress go, how many pages
/// are prepared at once, the clock, and the resource limits (spec 27 section 3.3, FR-PDF-431). Every exporter of chapters 27 to 30
/// takes these in its own options record.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Each setter checks its value, so a value that cannot work is
/// refused where it is set, with the name of the property, and a <see cref="ExportRuntimeOptions"/> that exists is always usable.
/// </para>
/// <para>
/// None of the settings changes the bytes of an unencrypted, unsigned export except <see cref="Time"/>, which feeds the dates that an
/// exporter writes when the document has none (FR-PDF-007).
/// </para>
/// </remarks>
public sealed record ExportRuntimeOptions
{
    private int _maxDegreeOfParallelism = 1;

    private TimeProvider _time = TimeProvider.System;

    /// <summary>
    /// Gets the sink that receives the diagnostics of the export, or <see langword="null"/> (the default) to report nothing; the
    /// exporter then keeps only what it puts into its summary.
    /// </summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>
    /// Gets the receiver of progress reports, or <see langword="null"/> (the default) to report none. An exporter reports each page
    /// once for the <c>scene</c> phase and once for the <c>write</c> phase, and the <c>fonts</c> and <c>finish</c> phases once each
    /// (FR-PDF-432). The exporter calls <see cref="IProgress{T}.Report"/> from the thread that works, so a receiver that touches a user
    /// interface marshals itself, as <see cref="Progress{T}"/> does.
    /// </summary>
    public IProgress<ExportProgress>? Progress { get; init; }

    /// <summary>
    /// Gets how many pages may have their scene built at the same time. The default is 1: pages are built one after the other. A larger
    /// value lets the exporter build up to that many pages ahead while it writes them strictly in page order, and the output is the same
    /// for every value (FR-PDF-007, FR-PDF-431). It must be at least 1.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is below 1.</exception>
    public int MaxDegreeOfParallelism
    {
        get => _maxDegreeOfParallelism;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxDegreeOfParallelism = value;
        }
    }

    /// <summary>
    /// Gets the clock of the export. The default is <see cref="TimeProvider.System"/>. An exporter reads it only where its chapter says
    /// so, for example for the modification date of an embedded file that has none, so that a fixed provider gives identical output.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public TimeProvider Time
    {
        get => _time;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _time = value;
        }
    }

    /// <summary>
    /// Gets the resource limits of the export (spec 05), or <see langword="null"/> (the default) for the limits of the presentation or
    /// the library default.
    /// </summary>
    public ResourceLimits? Limits { get; init; }
}
