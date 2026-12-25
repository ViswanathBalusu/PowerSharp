// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf;

/// <summary>Saves a presentation as an OpenDocument presentation: <c>.odp</c>, <c>.otp</c> or <c>.fodp</c> (spec 23 section 3, IR-ODP-002).</summary>
/// <remarks>
/// The document is made and its losses are known before the first byte is written (FR-ODP-400): with <see cref="ConversionLossPolicy.Fail"/> a save that would lose
/// something writes nothing. The presentation is not changed.
/// </remarks>
internal static class OdpPresentationSaver
{
    /// <summary>Saves a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="stream">The stream; it is left open.</param>
    /// <param name="format"><see cref="DocumentFormat.Odp"/>, <see cref="DocumentFormat.Otp"/> or <see cref="DocumentFormat.Fodp"/>.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">A token that cancels the save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are not valid, or the presentation has a password and the options OpenPGP recipients, or the key of a recipient has expired.</exception>
    /// <exception cref="FeatureNotSupportedException">The loss policy is <see cref="ConversionLossPolicy.Fail"/> and something would be lost, or a flat document is to be encrypted or signed, or an encrypted one signed.</exception>
    public static void Save(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        SecretValue? password = presentation.ExistingSecurity?.Password;
        IReadOnlyList<OpenPgpRecipient> recipients = options.Odp.Encryption.OpenPgpRecipients;
        if (password is not null && recipients.Count > 0)
        {
            throw new ArgumentException("An OpenDocument presentation is encrypted with a password or to OpenPGP recipients, not both. Call Security.RemovePassword, or save without recipients.", nameof(options));
        }

        bool encrypts = password is not null || recipients.Count > 0;
        IReadOnlyList<SignatureRequest> requests = presentation.ExistingSecurity?.Signatures.Queued ?? [];
        using var scope = new OperationScope(options.Limits, options.Diagnostics.CreateReporter(), options.Progress, options.TimeProvider, cancellation: cancellationToken);
        scope.Run(save =>
        {
            if (encrypts && format == DocumentFormat.Fodp)
            {
                RefuseFlat(save.Diagnostics);
            }

            OdfSigner.RequireSignable(requests, format, encrypts, save.Diagnostics);
            OdfConversionPlan plan = OdfConversionPlanner.PlanForSave(presentation, options, format, save);
            if (requests.Count > 0)
            {
                OdfSigner.Run(package => plan.Write(package, null), requests, presentation.Blobs, stream, save);
            }
            else if (!encrypts)
            {
                plan.Write(stream, null);
            }
            else
            {
                using var store = new BlobStore(presentation.Blobs.Options);
                using OdfEntryEncryptor encryptor = password is null
                    ? OdfEntryEncryptor.ForRecipients(options.Odp.Encryption, store, save)
                    : new OdfEntryEncryptor(password, options.Odp.Encryption, store, save);
                plan.Write(stream, encryptor);
            }

            save.Diagnostics.ThrowIfAborted();
            return true;
        });
    }

    private static void RefuseFlat(DiagnosticsReporter reporter)
    {
        const string Message = "A flat OpenDocument presentation (.fodp) cannot be encrypted. Nothing was written. Save as .odp, or call Security.RemovePassword and leave the OpenPGP recipients out to write a plain document.";
        reporter.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = Message,
            },
            new FeatureNotSupportedException(FormatErrorCodes.Write, Message));
    }
}
