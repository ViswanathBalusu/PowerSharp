// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Vba;
using PowerSharp.Vba.Signatures;

namespace PowerSharp;

// The security settings of the presentation (spec 32 section 3.3, T32.03.05). They exist for the whole life of the presentation but are
// created when they are first read: most presentations are not encrypted, and creating a node that is attached to its owner is not a
// mutation.
public sealed partial class Presentation
{
    private SecuritySettings? _security;

    /// <summary>
    /// Gets the security settings: the password encryption (IR-SEC-001). Never <see langword="null"/>; the presentation owns them for its
    /// whole life.
    /// </summary>
    public SecuritySettings Security => Volatile.Read(ref _security) ?? CreateOwned(ref _security, NewSecurity());

    /// <summary>Gets the security settings if they were created, without creating them.</summary>
    internal SecuritySettings? ExistingSecurity => Volatile.Read(ref _security);

    /// <summary>Verifies the signatures of the loaded VBA project without opening the project that the presentation holds.</summary>
    /// <returns>The results, one for each signature in the order of <see cref="VbaProject.Signatures"/>.</returns>
    internal IReadOnlyList<DigitalSignature> VerifyVbaSignatures()
    {
        return _vbaProjectReader is { } reader ? [.. VbaSignatureVerifier.Verify(reader, null).Select(VbaSignatureAdapter.ToSignature)] : [];
    }

    private SecuritySettings NewSecurity()
    {
        var settings = new SecuritySettings();
        settings.Signatures.Source = () => SourcePackage;
        settings.Signatures.Signer = PackageSigner.Instance;
        settings.Signatures.VbaSignatures = options => _vbaProjectReader is { } reader ? VbaSignatureVerifier.Verify(reader, options) : [];
        return settings;
    }

    // The one guard of every save: a presentation that asks for encryption (it has a password until RemovePassword is called, FR-SEC-058) is
    // only handed to a writer that declares that it encrypts. It runs before a target file is created and before any byte is written. A copy in memory for
    // the library itself, whose settings then say the same as these, is not a document that leaves without protection.
    private void RequireEncryption(IPresentationWriter writer, DocumentFormat format, SaveOptions options, bool isCopyInMemory = false)
    {
        RequireStrongEncryption(format, options);
        if (!isCopyInMemory)
        {
            RequireOpenPgpDecision(writer, format, options);
        }

        // The PPTX writer encrypts, but the flat XML form of a package has no encrypted form.
        if (ExistingSecurity is not { HasPassword: true } || (writer is IEncryptingPresentationWriter && format != DocumentFormat.PptxFlatXml))
        {
            return;
        }

        Refuse(options, FormattableString.Invariant($"Encrypting a document is not implemented for the format {format} (spec 32). Nothing was written. Call Security.RemovePassword to write a plain document."));
    }

    // A presentation that was opened with an OpenPGP key does not know for whom it was encrypted, so a save cannot encrypt it again by itself (FR-ODP-349). It does not
    // write a plain document without a word either: the caller names recipients, sets a password or removes the protection.
    private void RequireOpenPgpDecision(IPresentationWriter writer, DocumentFormat format, SaveOptions options)
    {
        if (ExistingSecurity is not { WasEncryptedToOpenPgp: true, HasPassword: false }
            || (format is DocumentFormat.Odp or DocumentFormat.Otp && options.Odp.Encryption.OpenPgpRecipients.Count > 0 && writer is IEncryptingPresentationWriter))
        {
            return;
        }

        Refuse(options, FormattableString.Invariant(
            $"The presentation was encrypted to OpenPGP recipients, and this save would write the format {format} without encryption. Nothing was written. Name the recipients in OdfEncryptionOptions.OpenPgpRecipients and save as .odp or .otp, set a password with Security.SetPassword, or call Security.RemovePassword to write a plain document."));
    }

    // A caller can ask that no password is trusted to a weak scheme (FR-SEC-079): the binary formats have only RC4 CryptoAPI, and a package can be kept in the
    // standard encryption that it was loaded with (FR-SEC-054). Both report PS3201 when they are written.
    private void RequireStrongEncryption(DocumentFormat format, SaveOptions options)
    {
        if (!options.Security.RequireStrongEncryption || ExistingSecurity is not { HasPassword: true } security)
        {
            return;
        }

        bool isBinary = format is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot;
        if (!isBinary && !(security.CurrentSettings?.Kind == EncryptionKind.Standard && PptxVariants.TryGetByFormat(format, out _)))
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.WeakLegacyEncryptionReadOrWritten;
        string scheme = isBinary ? "RC4 CryptoAPI, the only encryption of the format" : "the standard encryption, AES-128 without an integrity value";
        options.Diagnostics.CreateReporter().ReportAndThrow(
            descriptor,
            new FeatureNotSupportedException(
                descriptor.Code,
                FormattableString.Invariant(
                    $"SaveOptions.Security.RequireStrongEncryption refuses to save {format} with {scheme}, which is weak. Nothing was written. Save an OOXML format with agile encryption instead.")));
    }

    // The same guard for queued signatures: only a writer that declares that it signs gets a presentation with a request, so that no document that
    // was to be signed is written unsigned (FR-SEC-140).
    private void RequireSigning(IPresentationWriter writer, DocumentFormat format, SaveOptions options)
    {
        if (ExistingSecurity is not { Signatures.Queued.Count: > 0 } || writer is ISigningPresentationWriter)
        {
            return;
        }

        Refuse(options, FormattableString.Invariant($"Signing a document is not implemented for the format {format} (spec 32). Nothing was written. Save a PPTX-family format, .odp or a binary PowerPoint format to sign."));
    }

    // OPC signatures sign the parts of an OOXML package: a save to another format leaves them out and says so (FR-SEC-163).
    private void ReportSignaturesDroppedBy(IPresentationWriter writer, SaveOptions options)
    {
        if ((writer is not ISigningPresentationWriter || writer is Formats.Odf.OdfFormat or Formats.Ppt.PptFormat) && ExistingSecurity is not { Signatures.IsCleared: true } && SourcePackage is { } source && SignatureSaveStage.IsSigned(source.Package))
        {
            options.Diagnostics.CreateReporter().Report(DiagnosticDescriptors.SignaturesRemovedOrKeptInvalidBecause);
        }
    }

    private static void Refuse(SaveOptions options, string message)
    {
        options.Diagnostics.CreateReporter().ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
            },
            new FeatureNotSupportedException(FormatErrorCodes.Write, message));
    }
}
