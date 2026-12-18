// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Writer;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Previews the conversion of a presentation to the PowerPoint 97-2003 binary formats (spec 22 section 3.3, IR-PPT-003, FR-PPT-351).
/// </summary>
/// <remarks>
/// A preview runs the planner that the save runs before it writes (spec 22 section 6.8 step 2): it walks the model, finds what PPT cannot hold
/// exactly and returns the same <see cref="ConversionReport"/> that a save with the same options delivers to
/// <see cref="PptSaveOptions.ReportCollector"/>. It writes no output, does not change the presentation (its <see cref="Presentation.Version"/> is the
/// same afterwards), and reports no diagnostics.
/// </remarks>
public static class PptConversion
{
    /// <summary>Returns the report that a save to <paramref name="format"/> would produce, without writing anything.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="format">The PPT format: <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> or <see cref="DocumentFormat.Pot"/>.</param>
    /// <param name="options">
    /// The options of the save to preview, or <see langword="null"/> for the defaults of <see cref="PptSaveOptions"/>. The loss policy shapes the
    /// report: with <see cref="ConversionLossPolicy.DropAndReport"/> the approximations are reported as dropped. With
    /// <see cref="ConversionLossPolicy.Fail"/> the preview does not throw: it returns every planned loss, so that a pipeline sees what would block the save.
    /// </param>
    /// <param name="cancellationToken">Cancels the preview.</param>
    /// <returns>The report, aggregated per code and feature.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="format"/> is not a PPT format, or <paramref name="options"/> is invalid (the parameter name is that of the invalid property).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static ConversionReport Preview(
        Presentation presentation,
        DocumentFormat format,
        PptSaveOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return Preview(presentation, format, options, PptConversionPlanner.Default, cancellationToken);
    }

    /// <summary>The preview with the planner given, so that tests drive it with their own loss rules.</summary>
    internal static ConversionReport Preview(
        Presentation presentation,
        DocumentFormat format,
        PptSaveOptions? options,
        PptConversionPlanner planner,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(planner);
        return planner.Plan(presentation, options ?? new PptSaveOptions(), format, cancellationToken).Report;
    }
}
