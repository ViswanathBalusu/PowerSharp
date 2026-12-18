// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Security.Protection;

/// <summary>
/// The write protection ("password to modify") of a binary PPT file, preserved and not interpreted (spec 32 section 4.6, FR-SEC-095, open question 2).
/// </summary>
/// <remarks>
/// <para>
/// The structure and the algorithm that [MS-OFFCRYPTO] defines for the binary write protection of PowerPoint are not confirmed (open question 2 of chapter
/// 32), and no PowerPoint file with a password to modify is in the repository. Until they are, the data is carried as opaque bytes and nothing is claimed
/// about them: <see cref="Preserve"/> keeps the bytes that a reader found, byte for byte, as a part-level PPT record of <see cref="SecuritySettings"/>, from
/// where the PPT writer takes them back (<see cref="TryGetPreserved"/>); <see cref="Verify"/> answers <see cref="WriteProtectionCheck.NotVerifiable"/> with
/// PS3211, and <see cref="Set"/> refuses with a <see cref="FeatureNotSupportedException"/>. <see cref="IsStructureConfirmed"/> is the one switch that turns
/// verification and setting on; a task that confirms the structure replaces the two stubs and records its fixtures.
/// </para>
/// <para>
/// The record name <see cref="PreservedName"/> is a label of PowerSharp, not a record type of [MS-PPT]. Records and streams that the PPT reader does not know
/// are preserved by the generic mechanism (FR-PPT-012, FR-PPT-050) whatever this type does; what this type adds is the place where write protection data
/// that a reader identified is held, so that a later verification does not depend on how the reader found it.
/// </para>
/// </remarks>
internal static class PptWriteProtection
{
    /// <summary>The name of the preserved PPT record that holds the write-protection data.</summary>
    internal const string PreservedName = "PptWriteProtection";

    private const string VerificationDeduplicationKey = "pptWriteProtectionVerification";

    /// <summary>
    /// Gets a value indicating whether the structure and the algorithm of the PPT write protection are confirmed from [MS-OFFCRYPTO] and fixtures
    /// (open question 2). While <see langword="false"/> the data is preserved only.
    /// </summary>
    internal static bool IsStructureConfirmed => false;

    /// <summary>Gets a value indicating whether a password is checked against the preserved data; <see cref="IsStructureConfirmed"/>.</summary>
    internal static bool IsVerificationEnabled => IsStructureConfirmed;

    /// <summary>Gets a value indicating whether write protection can be set on a PPT file; <see cref="IsStructureConfirmed"/>.</summary>
    internal static bool IsSettingEnabled => IsStructureConfirmed;

    /// <summary>Gets whether the settings hold write-protection data of a PPT file.</summary>
    /// <param name="security">The security settings of a presentation.</param>
    /// <returns><see langword="true"/> when <see cref="Preserve"/> was called and nothing replaced it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="security"/> is <see langword="null"/>.</exception>
    internal static bool Has(SecuritySettings security)
    {
        return TryGetPreserved(security, out _);
    }

    /// <summary>Gets the preserved write-protection data.</summary>
    /// <param name="security">The security settings of a presentation.</param>
    /// <param name="data">The bytes as they were preserved, which must not be modified; empty when there are none.</param>
    /// <returns><see langword="true"/> when the settings hold the data.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="security"/> is <see langword="null"/>.</exception>
    internal static bool TryGetPreserved(SecuritySettings security, out ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(security);
        PreservedContent? preserved = security.PreservedOrNull;
        if (preserved is not null)
        {
            foreach (PreservedPayload payload in preserved)
            {
                if (IsWriteProtection(payload))
                {
                    data = payload.Data;
                    return true;
                }
            }
        }

        data = default;
        return false;
    }

    /// <summary>
    /// Keeps write-protection data that a reader found, replacing what was kept before, so that a PPT writer can emit the same bytes again (FR-SEC-095). The
    /// bytes are copied and not interpreted.
    /// </summary>
    /// <param name="security">The security settings of the presentation that is being loaded.</param>
    /// <param name="data">The bytes, for example the header and body of the record that holds them; they must not be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="security"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is empty.</exception>
    internal static void Preserve(SecuritySettings security, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(security);
        if (data.IsEmpty)
        {
            throw new ArgumentException("Write-protection data must not be empty.", nameof(data));
        }

        PreservedContent preserved = security.Preserved;
        for (int i = preserved.Count - 1; i >= 0; i--)
        {
            if (IsWriteProtection(preserved[i]))
            {
                preserved.RemoveAt(i);
            }
        }

        preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, PreservedName, data));
    }

    /// <summary>
    /// Checks a password against the preserved data. The structure is not confirmed, so nothing is checked: the protection stays preserved and unverified and
    /// PS3211 is reported once.
    /// </summary>
    /// <param name="password">The password; it is not read.</param>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <returns><see cref="WriteProtectionCheck.NotVerifiable"/> while <see cref="IsStructureConfirmed"/> is <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static WriteProtectionCheck Verify(SecretValue password, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(reporter);
        reporter.Report(DiagnosticDescriptors.WriteProtectionHashAlgorithmNotSupported, deduplicationKey: VerificationDeduplicationKey);
        return WriteProtectionCheck.NotVerifiable;
    }

    /// <summary>Sets write protection on a PPT file. It is not available until the structure is confirmed (open question 2).</summary>
    /// <param name="password">The password; it is not read.</param>
    /// <param name="reporter">The reporter of the operation, which takes the refusal.</param>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">Always, while <see cref="IsStructureConfirmed"/> is <see langword="false"/>.</exception>
    internal static void Set(SecretValue password, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(reporter);
        throw NotConfirmed(reporter);
    }

    private static FeatureNotSupportedException NotConfirmed(DiagnosticsReporter reporter)
    {
        const string Message = "Setting write protection on a PPT file is not available: its structure is not confirmed (spec 32 open question 2).";
        var exception = new FeatureNotSupportedException(FormatErrorCodes.Write, Message);
        reporter.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.NotImplemented,
                Message = Message,
            },
            exception);
        return exception;
    }
    private static bool IsWriteProtection(PreservedPayload payload)
    {
        return payload is { Format: PreservedFormat.Ppt, Kind: PreservedKind.Record, IsBinary: true }
            && string.Equals(payload.LocalName, PreservedName, StringComparison.Ordinal);
    }
}
