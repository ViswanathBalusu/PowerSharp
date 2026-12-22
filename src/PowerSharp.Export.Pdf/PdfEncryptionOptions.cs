// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Security;

namespace PowerSharp.Export.Pdf;

/// <summary>The passwords and permissions of an encrypted PDF (spec 27 section 3.4).</summary>
/// <remarks>The text form of the record never shows a password (FR-PDF-377).</remarks>
public sealed record PdfEncryptionOptions
{
    /// <summary>Gets the password that opens the document. The default is <see langword="null"/>: the document opens without a password.</summary>
    /// <remarks>The secret belongs to the caller, who disposes it after the export.</remarks>
    public SecretValue? UserPassword { get; init; }

    /// <summary>Gets the password that lifts the restrictions, or <see langword="null"/> (the default) for a random one that nobody knows.</summary>
    /// <remarks>The secret belongs to the caller, who disposes it after the export.</remarks>
    public SecretValue? OwnerPassword { get; init; }

    /// <summary>Gets the algorithm. The default is <see cref="PdfEncryptionAlgorithm.Aes256"/>.</summary>
    public PdfEncryptionAlgorithm Algorithm { get; init; } = PdfEncryptionAlgorithm.Aes256;

    /// <summary>Gets what readers may do who opened the document with the user password. The default is <see cref="PdfPermissions.All"/>.</summary>
    public PdfPermissions Permissions { get; init; } = PdfPermissions.All;

    /// <summary>Gets a value that tells whether the XMP metadata is encrypted. The default is <see langword="true"/>; RC4 always encrypts it.</summary>
    public bool EncryptMetadata { get; init; } = true;

    /// <summary>Gets the source of random bytes, or <see langword="null"/> (the default) for the random number generator of the system.</summary>
    public PdfRandomFill? Random { get; init; }

    internal void Validate()
    {
        PdfOptionChecks.Defined(Algorithm, nameof(Algorithm));
        if ((Permissions & ~PdfPermissions.All) != 0)
        {
            throw new System.ArgumentOutOfRangeException(nameof(Permissions), Permissions, "The value has a flag that is not defined.");
        }
    }

    // The generated member would show the passwords.
    private bool PrintMembers(StringBuilder builder)
    {
        _ = builder.Append(
            CultureInfo.InvariantCulture,
            $"UserPassword = ***, OwnerPassword = ***, Algorithm = {Algorithm}, Permissions = {Permissions}, EncryptMetadata = {EncryptMetadata}, Random = {(Random is null ? "system" : "custom")}");
        return true;
    }
}
