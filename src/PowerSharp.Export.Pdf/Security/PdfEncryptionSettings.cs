// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The encryption part of the settings of a <see cref="PdfDocumentWriter"/> (spec 27 section 3.4, <c>PdfEncryptionOptions</c>): the
/// input of <see cref="PdfSecurityHandler"/>. It stands in for the public options record until the options of S27.03 exist, and has the same
/// members and defaults.
/// </summary>
/// <remarks>
/// The passwords are secret: <see cref="ToString"/> shows neither of them, and nothing in the writer copies them into a diagnostic, an
/// exception or a result (FR-PDF-377).
/// </remarks>
internal sealed record PdfEncryptionSettings
{
    /// <summary>Gets the user password; <see langword="null"/> or empty opens the file without a password.</summary>
    public string? UserPassword { get; init; }

    /// <summary>Gets the owner password; <see langword="null"/> asks for a random one that nobody knows (FR-PDF-366).</summary>
    public string? OwnerPassword { get; init; }

    /// <summary>Gets the algorithm: AES-256 unless set (FR-PDF-378).</summary>
    public PdfEncryptionAlgorithm Algorithm { get; init; } = PdfEncryptionAlgorithm.Aes256;

    /// <summary>Gets the permissions of a reader who opened the file with the user password; every permission unless set.</summary>
    public PdfPermissions Permissions { get; init; } = PdfPermissions.All;

    /// <summary>Gets a value that tells whether the XMP metadata is encrypted; honoured for AES only (FR-PDF-372).</summary>
    public bool EncryptMetadata { get; init; } = true;

    /// <summary>Gets the source of random bytes, or <see langword="null"/> for <see cref="System.Security.Cryptography.RandomNumberGenerator"/> (FR-PDF-379).</summary>
    public PdfRandomFill? Random { get; init; }

    /// <summary>Gets a value that tells whether the profile is an accessibility profile (PDF/UA, WTPDF), which forces <see cref="PdfPermissions.ExtractForAccessibility"/> (FR-PDF-369).</summary>
    public bool AccessibilityProfile { get; init; }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"PdfEncryptionSettings {{ Algorithm = {Algorithm}, Permissions = {Permissions}, EncryptMetadata = {EncryptMetadata}, UserPassword = ***, OwnerPassword = *** }}");
    }
}
