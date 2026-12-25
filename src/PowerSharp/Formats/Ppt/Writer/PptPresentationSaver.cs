// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Saves a presentation in the binary format of PowerPoint 97 to 2003: the plan with its report, the parts in memory, then the compound file (FR-PPT-340, FR-PPT-351).</summary>
/// <remarks>
/// The stream gets its first byte when nothing can fail for a loss any more. The presentation is not changed. With queued signatures the finished file waits in the store of the
/// presentation and is signed as the last step (FR-SEC-164, FR-SEC-173).
/// </remarks>
internal static class PptPresentationSaver
{
    /// <summary>Saves a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="stream">Receives the file; it stays open.</param>
    /// <param name="format">Ppt, Pps or Pot.</param>
    /// <param name="options">The options; <see cref="SaveOptions.Ppt"/> has those of the format.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid, or a queued signature cannot be made; the message names its certificate.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no slide master, or the caller wants no signature to be left out and one would be.</exception>
    /// <exception cref="FeatureNotSupportedException">The loss policy is <see cref="Conversion.ConversionLossPolicy.Fail"/> and something would be lost, or the caller requires strong encryption (PS3201), which the format does not have.</exception>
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
            // The save methods of the presentation refuse too, before a target file exists. This is for every other caller, and also for a loaded file that is written again.
            if (options.Security.RequireStrongEncryption && presentation.ExistingSecurity is { HasPassword: true })
            {
                throw PptPersistEncryptor.Refused(save.Diagnostics, new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName));
            }

            IReadOnlyList<SignatureRequest> requests = presentation.ExistingSecurity?.Signatures.Queued ?? [];
            SignatureStage.RequireSignable(requests);
            PptConversionPlan plan = PptConversionPlanner.Default.PlanForSave(presentation, options.Ppt, format, save, options);
            if (requests.Count > 0)
            {
                BinaryXmlSigner.Run(file => WriteFile(plan, presentation, file, format, options, save), requests, options.Security.Signatures, presentation.Blobs, stream, save);
            }
            else
            {
                WriteFile(plan, presentation, stream, format, options, save);
            }

            save.Diagnostics.ThrowIfAborted();
            return true;
        });
    }

    private static void WriteFile(PptConversionPlan plan, Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, OperationScope scope)
    {
        if (plan.Unchanged is { } unchanged)
        {
            WriteAgain(unchanged, presentation, stream, scope);
        }
        else
        {
            PptPackageWriter.Write(plan.Parts!, format, options.Ppt.RootStorageClassId, stream, scope);
        }
    }

    // The loaded file with its signatures, which nothing changed (FR-SEC-172). One with a password has the same password again.
    private static void WriteAgain(IBlobSource file, Presentation presentation, Stream stream, OperationScope scope)
    {
        if (presentation.ExistingSecurity is { HasPassword: true })
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.WeakLegacyEncryptionReadOrWritten, new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName));
        }

        using Stream content = file.OpenRead();
        byte[] buffer = new byte[81920];
        for (int count = content.Read(buffer); count > 0; count = content.Read(buffer))
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            stream.Write(buffer, 0, count);
        }
    }
}
