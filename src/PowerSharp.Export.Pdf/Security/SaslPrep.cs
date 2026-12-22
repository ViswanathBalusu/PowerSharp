// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// Password preparation of the revision 6 standard security handler (ISO 32000-2 section 7.6.4.3.3, spec 27 FR-PDF-365): <see cref="SaslPrepProfile"/>,
/// which the PDF import uses too, with the diagnostic of the export.
/// </summary>
/// <remarks>
/// A password that fails a check of the profile is rejected with <c>PS2731</c>; neither the diagnostic nor the exception names the password or the character.
/// </remarks>
internal static class SaslPrep
{
    /// <summary>The longest prepared password, in UTF-8 bytes (ISO 32000-2 Algorithm 2.A).</summary>
    public const int MaxPasswordBytes = SaslPrepProfile.MaxPasswordBytes;

    /// <summary>
    /// Prepares a password (SASLprep, then UTF-8, then the first 127 bytes) as revision 6 uses it for every algorithm.
    /// </summary>
    /// <param name="password">The password; <see langword="null"/> is the empty password.</param>
    /// <param name="reporter">The reporter that receives <c>PS2731</c> before the exception is thrown, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The password bytes, 0 to 127 of them. Truncation is at a byte boundary, as the algorithm says, and may cut a character.</returns>
    /// <exception cref="PowerSharpException">The password contains a prohibited or unassigned character, or breaks the bidirectional rule, code <c>PS2731</c>. The password is not part of the message.</exception>
    public static byte[] PrepareToUtf8(string? password, DiagnosticsReporter? reporter = null)
    {
        if (string.IsNullOrEmpty(password))
        {
            return [];
        }

        if (SaslPrepProfile.TryPrepareToUtf8(password) is { } prepared)
        {
            return prepared;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.PasswordContainsCharactersAlgorithmCannotEncode;
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(
            descriptor,
            new PowerSharpException(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty)));
        return [];
    }

    /// <inheritdoc cref="SaslPrepProfile.TryPrepare"/>
    public static bool TryPrepare(string password, [NotNullWhen(true)] out string? prepared)
    {
        return SaslPrepProfile.TryPrepare(password, out prepared);
    }

    /// <inheritdoc cref="SaslPrepProfile.IsMappedToNothing"/>
    public static bool IsMappedToNothing(int codePoint)
    {
        return SaslPrepProfile.IsMappedToNothing(codePoint);
    }

    /// <inheritdoc cref="SaslPrepProfile.IsNonAsciiSpace"/>
    public static bool IsNonAsciiSpace(int codePoint)
    {
        return SaslPrepProfile.IsNonAsciiSpace(codePoint);
    }

    /// <inheritdoc cref="SaslPrepProfile.IsProhibitedByTables"/>
    public static bool IsProhibitedByTables(int codePoint)
    {
        return SaslPrepProfile.IsProhibitedByTables(codePoint);
    }

    /// <inheritdoc cref="SaslPrepProfile.IsInTableD1"/>
    public static bool IsInTableD1(int codePoint)
    {
        return SaslPrepProfile.IsInTableD1(codePoint);
    }
}
