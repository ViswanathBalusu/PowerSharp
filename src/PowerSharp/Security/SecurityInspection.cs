// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;

namespace PowerSharp.Security;

/// <summary>
/// A sensitivity label as <see cref="SecurityInspection.Labels"/> lists it: the values of a <see cref="SensitivityLabel"/> of a loaded presentation, without the presentation (FR-SEC-188).
/// </summary>
/// <param name="Id">The label ID.</param>
/// <param name="SiteId">The tenant (site) ID.</param>
/// <param name="Enabled">The <c>enabled</c> flag.</param>
/// <param name="Removed">The <c>removed</c> flag: the label was taken away and is kept as the audit trail.</param>
/// <param name="Method">How the label was assigned.</param>
/// <param name="ContentMarkings">The content markings that the label asks for; metadata only.</param>
/// <param name="Name">The name from the legacy <c>MSIP_Label_*_Name</c> property, or <see langword="null"/>.</param>
/// <param name="SetDate">The time from the legacy <c>MSIP_Label_*_SetDate</c> property, or <see langword="null"/>.</param>
/// <param name="ActionId">The ID from the legacy <c>MSIP_Label_*_ActionId</c> property, or <see langword="null"/>.</param>
internal sealed record InspectedLabel(
    Guid Id,
    Guid SiteId,
    bool Enabled,
    bool Removed,
    LabelAssignmentMethod Method,
    ContentMarkings ContentMarkings,
    string? Name,
    DateTimeOffset? SetDate,
    Guid? ActionId);

/// <summary>
/// The parameters of the encryption of a container as <see cref="SecurityInspector"/> reports them without a password (spec 32 section 4.1,
/// FR-SEC-006): kind, cipher, key size, hash, spin count and whether the package carries an integrity value. It describes the scheme only and
/// carries no salt, key, verifier or password.
/// </summary>
/// <param name="Kind">
/// The scheme, or <see langword="null"/> for ODF encryption: <see cref="EncryptionKind"/> names the three schemes of <see cref="SecuritySettings"/>
/// and has no member for ODF (a gap of spec 32 section 3.3, reported with the task T32.03.04).
/// </param>
/// <param name="Cipher">The cipher and its chaining mode: <c>AES-CBC</c>, <c>AES-CFB</c>, <c>AES-ECB</c>, <c>AES-GCM</c>, <c>3DES-CBC</c>, <c>Blowfish-CFB</c>, <c>RC4</c> or <c>Unknown</c>.</param>
/// <param name="KeyBits">The key size in bits.</param>
/// <param name="Hash">The hash algorithm of the key derivation by its [MS-OFFCRYPTO] name (<c>SHA1</c>, <c>SHA256</c>, <c>SHA384</c>, <c>SHA512</c>) or <c>Unknown</c>.</param>
/// <param name="SpinCount">The number of hash iterations (or PBKDF2 iterations) of the key derivation, or <see langword="null"/> when the descriptor does not say.</param>
/// <param name="HasIntegrity">Whether the package carries a data integrity value (agile HMAC, ODF GCM tag).</param>
internal sealed record EncryptionDescription(EncryptionKind? Kind, string Cipher, int KeyBits, string Hash, int? SpinCount, bool HasIntegrity)
{
    /// <summary>The name that stands for a value that the descriptor gives and the inspector does not recognize.</summary>
    internal const string UnknownName = "Unknown";

    /// <summary>Converts the description to the public record of <see cref="SecuritySettings.Encryption"/>.</summary>
    /// <returns>The record, or <see langword="null"/> for ODF encryption, whose scheme <see cref="EncryptionKind"/> does not name.</returns>
    internal EncryptionInfo? ToInfo()
    {
        return Kind is { } kind ? new EncryptionInfo(kind, Cipher, KeyBits, Hash, SpinCount, HasIntegrity) : null;
    }
}

/// <summary>
/// What <see cref="SecurityInspector.Inspect"/> learns about the protection of a document without a password and without decrypting anything
/// (spec 32 section 4.1, FR-SEC-006, FR-SEC-007, IR-SEC-003; spec 07 FR-DOM-305).
/// </summary>
/// <remarks>
/// A member that says <see langword="null"/> is not readable for the document: write protection, signatures and labels of an encrypted OOXML package
/// are inside the encrypted package, and the other formats store some of them elsewhere (the tasks of the stories S32.04, S32.09 and S32.10 read those).
/// </remarks>
/// <param name="Container">What the detector found: scheme, format family and the rejection when the scheme cannot be handled. Never <see langword="null"/>.</param>
/// <param name="Encryption">
/// The description of the encryption, or <see langword="null"/> when the document is not password encrypted, the scheme is rejected, or the
/// encryption is ODF's (<see cref="EncryptionDescription.Kind"/> is then <see langword="null"/> and the description is set).
/// </param>
/// <param name="IsDescriptorRead">
/// <see langword="true"/> when <paramref name="Encryption"/> was read from the descriptor of the container. <see langword="false"/> for an encrypted PPT whose
/// session container no decryptor has read yet: the key size is then PowerPoint's default of 128 bits, not a value of the file.
/// </param>
/// <param name="PropertiesReadable">
/// Whether the document properties can be read without the password (FR-SEC-007): <see langword="false"/> for an encrypted OOXML package and for an
/// encrypted PPT whose property sets are in the <c>EncryptedSummary</c> stream, <see langword="true"/> otherwise.
/// </param>
/// <param name="IsIrmProtected">Whether the document is protected by rights management (FR-SEC-200); such a document is not password encrypted and does not load.</param>
/// <param name="IsWriteProtected">Whether the document has write protection (<c>p:modifyVerifier</c>); <see langword="null"/> when the format or the encryption hides it.</param>
/// <param name="HasSignatures">Whether the document has digital signatures; <see langword="null"/> when the format or the encryption hides them.</param>
/// <param name="HasSensitivityLabels">
/// Whether the document has sensitivity labels: a label metadata part, or legacy <c>MSIP_Label_*</c> custom properties that make labels (FR-SEC-182);
/// <see langword="null"/> when the format or the encryption hides them (for PPT and ODF: the property sets or <c>meta.xml</c> are encrypted, FR-SEC-186, FR-SEC-187).
/// </param>
/// <param name="InnerFormat">
/// The format family of the content of a rights-managed document (FR-SEC-201): <see cref="DocumentFormat.Pptx"/> when the compound file holds an
/// <c>EncryptedPackage</c> stream (an OOXML package, whose variant is inside the protection), otherwise the member of the PPT family that the file name
/// selects (a binary document); <see langword="null"/> when the document is not rights managed. It is a family, not a promise that the content is a
/// presentation: nothing of the protected content is read.
/// </param>
/// <param name="Labels">
/// The sensitivity labels that the document stores unencrypted, in file order, read without loading the presentation: the labels of the label metadata part with the legacy
/// properties merged in (spec 32 section 6.5, FR-SEC-188). It is <see langword="null"/> exactly when <paramref name="HasSensitivityLabels"/> is.
/// </param>
internal sealed record SecurityInspection(
    EncryptedContainerInfo Container,
    EncryptionDescription? Encryption,
    bool IsDescriptorRead,
    bool PropertiesReadable,
    bool IsIrmProtected,
    bool? IsWriteProtected,
    bool? HasSignatures,
    bool? HasSensitivityLabels,
    DocumentFormat? InnerFormat = null,
    IReadOnlyList<InspectedLabel>? Labels = null)
{
    /// <summary>
    /// Gets a value indicating whether the document is encrypted: password encrypted with any scheme, supported or not, or rights managed
    /// (spec 07 <c>IsEncrypted</c>).
    /// </summary>
    internal bool IsEncrypted => Container.IsEncrypted || IsIrmProtected;

    /// <summary>
    /// Gets a value indicating whether a password opens the document: it is encrypted with a password scheme, and the scheme is not the extensible
    /// one (which can be any key encryptor), not OpenPGP and not rights management (spec 07 <c>IsPasswordProtected</c>).
    /// </summary>
    internal bool IsPasswordProtected => Container.IsEncrypted && Container.Scheme != EncryptedContainerScheme.Extensible && !Container.NeedsOpenPgpKey && !IsIrmProtected;
}
