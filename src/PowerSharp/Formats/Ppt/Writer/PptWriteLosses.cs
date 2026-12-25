// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Takes the losses that only the writers find, such as a picture that nothing can convert or a movie without a file to link to.</summary>
/// <remarks>
/// In a planned save they go into the report of the plan, which gives the diagnostics (FR-PPT-350). A writer that is used without a plan reports the diagnostic itself.
/// </remarks>
/// <param name="reporter">Receives the diagnostics when there is no plan.</param>
/// <param name="recorder">The losses of the plan, or <see langword="null"/>.</param>
internal sealed class PptWriteLosses(DiagnosticsReporter reporter, PptLossRecorder? recorder = null)
{
    /// <summary>Gets or sets the shape, page or other element that is written now.</summary>
    internal object? Element { get; set; }

    /// <summary>Gets a value indicating whether the losses go into the report of a plan.</summary>
    internal bool IsPlanned => recorder is not null;

    /// <summary>Tells whether the plan leaves out a feature of an element (<see cref="PptLossRecorder.IsOmitted"/>).</summary>
    /// <param name="element">The element.</param>
    /// <param name="feature">The feature key.</param>
    /// <returns><see langword="true"/> when the writer has to leave it out.</returns>
    internal bool IsOmitted(object element, string feature)
    {
        return recorder?.IsOmitted(element, feature) == true;
    }

    /// <summary>Tells whether an element loses something in the file, by the plan or by what the writers found until now (FR-PPT-370).</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when it has a loss.</returns>
    internal bool IsDowngraded(object element)
    {
        return recorder?.Elements.ContainsKey(element) == true;
    }

    /// <summary>Reports a loss.</summary>
    /// <param name="descriptor">The diagnostic.</param>
    /// <param name="kind">What happens.</param>
    /// <param name="severity">How much it matters.</param>
    /// <param name="feature">The feature key.</param>
    /// <param name="action">What is written instead.</param>
    /// <param name="element">What loses it; <see cref="Element"/> by default.</param>
    /// <param name="stream">The stream of the diagnostic.</param>
    /// <param name="arguments">The arguments of the message of the diagnostic.</param>
    /// <param name="key">Losses with the same key are one diagnostic.</param>
    /// <returns><see langword="false"/> when the options ask to leave out what can only be approximated (<see cref="ConversionLossPolicy.DropAndReport"/>).</returns>
    internal bool Report(
        DiagnosticDescriptor descriptor,
        ConversionLossKind kind,
        LossSeverity severity,
        string feature,
        string action,
        object? element = null,
        string stream = PptStreamSet.PowerPointDocumentName,
        KeyValuePair<string, string>[]? arguments = null,
        string? key = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (recorder is not null)
        {
            recorder.Begin(element ?? Element ?? recorder.Presentation);
            return recorder.Report(descriptor.Code.ToString(), kind, severity, feature, action) != PptMapping.Omit;
        }

        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(descriptor, new DiagnosticLocation(stream), arguments, key);
        }

        return kind != ConversionLossKind.Dropped;
    }
}
