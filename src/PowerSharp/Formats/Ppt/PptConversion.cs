// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;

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
    /// <param name="format">The PPT format: <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> or <see cref="DocumentFormat.Pot"/>, or an OpenDocument format: <see cref="DocumentFormat.Odp"/>, <see cref="DocumentFormat.Otp"/> or <see cref="DocumentFormat.Fodp"/> (IR-ODP-003).</param>
    /// <param name="options">
    /// The options of the save to preview, or <see langword="null"/> for the defaults of <see cref="PptSaveOptions"/>. The loss policy shapes the
    /// report: with <see cref="ConversionLossPolicy.DropAndReport"/> the approximations are reported as dropped. With
    /// <see cref="ConversionLossPolicy.Fail"/> the preview does not throw: it returns every planned loss, so that a pipeline sees what would block the save.
    /// For an OpenDocument format only the loss policy is taken; the overload with <see cref="SaveOptions"/> takes all options of such a save.
    /// </param>
    /// <param name="cancellationToken">Cancels the preview.</param>
    /// <returns>The report, aggregated per code and feature.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="format"/> is neither a PPT nor an OpenDocument format, or <paramref name="options"/> is invalid (the parameter name is that of the invalid property).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    // The second parameter tells the overloads apart, so no call is ambiguous; RS0027 guards against overloads that take over existing calls.
#pragma warning disable RS0027
    public static ConversionReport Preview(
        Presentation presentation,
        DocumentFormat format,
        PptSaveOptions? options = null,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0027
    {
        return Preview(presentation, format, options, PptConversionPlanner.Default, cancellationToken);
    }

    /// <summary>Returns the report that <see cref="Presentation.Save(System.IO.Stream, DocumentFormat, SaveOptions?)"/> with the same options would produce, without writing anything.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">
    /// The options of the save to preview. A PPT format uses <see cref="SaveOptions.Ppt"/> and an OpenDocument format <see cref="SaveOptions.Odp"/>, whose version and extensions
    /// decide what the file can hold. Both use the slides and the layout services of the save, so that a chart or an equation that a service can draw is reported as a picture and
    /// not as dropped. No report collector is called, and no diagnostics are reported.
    /// </param>
    /// <param name="format">A PPT format or an OpenDocument format, as for the other overload.</param>
    /// <param name="cancellationToken">Cancels the preview.</param>
    /// <returns>The report, aggregated per code and feature.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="format"/> is neither a PPT nor an OpenDocument format, or <paramref name="options"/> is invalid (the parameter name is that of the invalid property).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static ConversionReport Preview(Presentation presentation, SaveOptions options, DocumentFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        if (IsOpenDocument(format))
        {
            return OdfConversionPlanner.Preview(presentation, options with { Diagnostics = DiagnosticsOptions.Default }, format, cancellationToken);
        }

        options.Validate();
        return PptConversionPlanner.Default.Plan(presentation, options.Ppt, format, options, null, cancellationToken).Report;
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
        if (IsOpenDocument(format))
        {
            var save = new SaveOptions { Odp = new OdpSaveOptions { LossPolicy = options?.LossPolicy ?? ConversionLossPolicy.ApproximateAndReport } };
            return OdfConversionPlanner.Preview(presentation, save, format, cancellationToken);
        }

        return planner.Plan(presentation, options ?? new PptSaveOptions(), format, cancellationToken).Report;
    }

    private static bool IsOpenDocument(DocumentFormat format)
    {
        return format is DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp;
    }
}
