// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Pdf.Security;

/// <summary>
/// Applies the permissions of an encrypted document to an import (ISO 32000-2 table 22, spec 31 FR-IMP-087, FR-IMP-088), before anything is created.
/// </summary>
internal static class PermissionGate
{
    /// <summary>The name in the report of permission bit 3: print the document.</summary>
    public const string Print = "print";

    /// <summary>The name in the report of permission bit 5: copy or otherwise extract text and graphics.</summary>
    public const string Copy = "copy";

    private const int PrintBit = 1 << 2;
    private const int CopyBit = 1 << 4;

    /// <summary>Checks whether a document may be imported in a mode.</summary>
    /// <param name="security">The encryption of the document, or <see langword="null"/> when it is not encrypted.</param>
    /// <param name="mode">The mode of the import.</param>
    /// <param name="policy">The policy of the caller.</param>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <returns>The permissions that were denied and overridden, for <see cref="Formats.ImportReport.OverriddenPermissions"/>; empty when the import is permitted.</returns>
    /// <exception cref="PowerSharpException">The permissions deny the mode and the policy is <see cref="PdfPermissionPolicy.Honor"/> (PS3118).</exception>
    public static IReadOnlyList<string> Check(PdfSecurity? security, PdfImportMode mode, PdfPermissionPolicy policy, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        (int bit, string name) = mode == PdfImportMode.Picture ? (PrintBit, Print) : (CopyBit, Copy);
        if (security is null || security.Access == PdfAccess.Owner || (security.Permissions & bit) != 0)
        {
            return [];
        }

        if (policy == PdfPermissionPolicy.Honor)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.PdfPermissionDenied;
            reporter.ReportAndThrow(
                descriptor,
                new PowerSharpException(
                    descriptor.Code,
                    descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty) + " The mode " + mode + " needs the permission '" + name + "'."));
        }

        return [name];
    }
}
