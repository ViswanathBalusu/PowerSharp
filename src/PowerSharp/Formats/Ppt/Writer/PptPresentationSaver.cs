// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Saves a presentation in the binary format of PowerPoint 97 to 2003: the plan with its report, the parts in memory, then the compound file (FR-PPT-340, FR-PPT-351).</summary>
/// <remarks>The stream gets its first byte when nothing can fail for a loss any more. The presentation is not changed.</remarks>
internal static class PptPresentationSaver
{
    /// <summary>Saves a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="stream">Receives the file; it stays open.</param>
    /// <param name="format">Ppt, Pps or Pot.</param>
    /// <param name="options">The options; <see cref="SaveOptions.Ppt"/> has those of the format.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no slide master.</exception>
    /// <exception cref="FeatureNotSupportedException">The loss policy is <see cref="Conversion.ConversionLossPolicy.Fail"/> and something would be lost.</exception>
    internal static void Save(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (presentation.Masters.Count == 0)
        {
            throw new InvalidOperationException("The presentation has no slide master (INV-DOM-3), so it cannot be saved.");
        }

        using var scope = new OperationScope(options.Limits, options.Diagnostics.CreateReporter(), options.Progress, options.TimeProvider, cancellation: cancellationToken);
        scope.Run(save =>
        {
            PptConversionPlan plan = PptConversionPlanner.Default.PlanForSave(presentation, options.Ppt, format, save, options);
            PptPackageWriter.Write(plan.Parts!, format, options.Ppt.RootStorageClassId, stream, save);
            save.Diagnostics.ThrowIfAborted();
            return true;
        });
    }
}
