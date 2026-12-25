// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Security;

/// <summary>
/// The encryption scheme that <see cref="EncryptedContainerDetector"/> found in a container, which also says which decryptor the
/// container is routed to (spec 32 section 4.1, FR-SEC-001, FR-SEC-002, FR-SEC-011).
/// </summary>
internal enum EncryptedContainerScheme
{
    /// <summary>The container is not encrypted.</summary>
    None = 0,

    /// <summary>
    /// OOXML agile encryption: <c>EncryptionInfo</c> version 4.4 with the reserved value 0x40, an XML descriptor. Routed to the OOXML
    /// decryptor of story S32.01.
    /// </summary>
    Agile,

    /// <summary>
    /// OOXML standard encryption: <c>EncryptionInfo</c> version 2.2, 3.2 or 4.2 with <c>fCryptoAPI</c> and <c>fAES</c>. Routed to the
    /// OOXML decryptor of story S32.01.
    /// </summary>
    Standard,

    /// <summary>OOXML extensible encryption (version 3.3 or 4.3): rejected with PS3207.</summary>
    Extensible,

    /// <summary>
    /// PPT RC4 CryptoAPI encryption, announced by the encrypted header token of the <c>Current User</c> stream. Routed to the persist-object
    /// decryptor that story S32.02 implements for the PPT reader of story S22.02.
    /// </summary>
    Rc4CryptoApi,

    /// <summary>Binary-document RC4 without CryptoAPI (version 1.1): rejected with PS3207, PowerPoint does not use it for presentations.</summary>
    BinaryRc4,

    /// <summary>
    /// Binary-document XOR obfuscation ([MS-OFFCRYPTO]): rejected with PS3207, PowerPoint does not use it for presentations. It is recognized by the
    /// first 16-bit field of the session, which is 0 where it is the encryption type of the binary layouts that have an XOR method and no
    /// <c>EncryptionVersionInfo</c> of [MS-OFFCRYPTO] has the major version 0.
    /// </summary>
    XorObfuscation,

    /// <summary>
    /// An <c>EncryptionInfo</c> or session version that [MS-OFFCRYPTO] does not define, flags that do not fit the version, or a header that is
    /// too short: rejected with PS3207 (not supported) or PS3208 (damaged), as <see cref="EncryptedContainerInfo.Rejection"/> says.
    /// </summary>
    Unrecognized,

    /// <summary>ODF encryption: entries of the manifest have <c>manifest:encryption-data</c>. Routed to the ODF decryptor of story S23.</summary>
    Odf,
}

/// <summary>
/// The version fields that select an encryption scheme: the two 16-bit version numbers of <c>EncryptionVersionInfo</c> and the 32-bit flags
/// (the <c>Reserved</c> value of agile encryption or the <c>Flags</c> of the standard header) that follow them ([MS-OFFCRYPTO] 2.3.4.1 and 2.3.4.5).
/// </summary>
/// <param name="Major">The major version.</param>
/// <param name="Minor">The minor version.</param>
/// <param name="Flags">The flags or reserved value after the version.</param>
internal readonly record struct EncryptionVersion(ushort Major, ushort Minor, uint Flags)
{
    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor} (flags 0x{Flags:X})");
    }
}

/// <summary>
/// Why a container is rejected: the registered code, a one-line message without document text, the part it concerns and whether the
/// container is damaged (an exception of <see cref="CorruptDocumentException"/>) or merely not supported
/// (<see cref="UnsupportedFormatException"/>).
/// </summary>
/// <param name="Descriptor">The descriptor of the code: PS3207, PS3208 or, for ODF, PS2336.</param>
/// <param name="Message">The message of the exception; it names no text of the document, only numbers and fixed words.</param>
/// <param name="PartName">The stream or part the rejection concerns, or <see langword="null"/>.</param>
/// <param name="IsStructural"><see langword="true"/> when the container is damaged, <see langword="false"/> when the scheme is not supported.</param>
internal sealed record EncryptionRejection(DiagnosticDescriptor Descriptor, string Message, string? PartName, bool IsStructural);

/// <summary>
/// What <see cref="EncryptedContainerDetector"/> found out about a container without a password (spec 32 section 4.1, FR-SEC-001): whether
/// it is encrypted, the scheme and with it the decryptor it is routed to, the format family, and whether the scheme can be handled.
/// </summary>
/// <param name="Scheme">The scheme; <see cref="EncryptedContainerScheme.None"/> when the container is not encrypted.</param>
/// <param name="Format">
/// The format family of the content: <see cref="DocumentFormat.Pptx"/> for an encrypted OOXML package (the inner format is known only after
/// decryption), the member of the PPT family that the file name selects for an encrypted PPT, <see cref="DocumentFormat.Odp"/> or
/// <see cref="DocumentFormat.Otp"/> for ODF; <see langword="null"/> when the container is not encrypted or its format is not that of a presentation.
/// </param>
/// <param name="Version">The version fields of the <c>EncryptionInfo</c> or session header that selected the scheme, or <see langword="null"/> when none was read.</param>
/// <param name="Rejection">Why the container cannot be handled, or <see langword="null"/> when it can.</param>
internal sealed record EncryptedContainerInfo(
    EncryptedContainerScheme Scheme,
    DocumentFormat? Format = null,
    EncryptionVersion? Version = null,
    EncryptionRejection? Rejection = null)
{
    /// <summary>Gets the result for a container that is not encrypted.</summary>
    internal static EncryptedContainerInfo NotEncrypted { get; } = new(EncryptedContainerScheme.None);

    /// <summary>Gets a value indicating whether the container is encrypted to OpenPGP recipients (FR-ODP-349), so that a private key opens it and not a password.</summary>
    internal bool NeedsOpenPgpKey { get; init; }

    /// <summary>Gets a value indicating whether the container is encrypted, whether or not the scheme is supported.</summary>
    internal bool IsEncrypted => Scheme != EncryptedContainerScheme.None;

    /// <summary>Gets a value indicating whether the container is encrypted with a scheme that is routed to a decryptor.</summary>
    internal bool IsSupported => IsEncrypted && Rejection is null;
}
