// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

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

    private SecuritySettings NewSecurity()
    {
        var settings = new SecuritySettings();
        settings.Signatures.Source = () => SourcePackage;
        return settings;
    }

    // The one guard of every save: a presentation that asks for encryption (it has a password until RemovePassword is called, FR-SEC-058) is
    // only handed to a writer that declares that it encrypts. It runs before a target file is created and before any byte is written.
    private void RequireEncryption(IPresentationWriter writer, DocumentFormat format, SaveOptions options)
    {
        if (ExistingSecurity is not { HasPassword: true } || writer is IEncryptingPresentationWriter)
        {
            return;
        }

        string message = FormattableString.Invariant($"Encrypting a document is not implemented yet for the format {format} (spec 32). Nothing was written. Call Security.RemovePassword to write a plain document.");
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
