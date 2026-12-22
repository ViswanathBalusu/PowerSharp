// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp;

/// <summary>
/// What <see cref="Presentation.Inspect(string, InspectOptions?)"/> learns about a document without loading it (spec 01 section 5, spec 07
/// section 3.4, FR-DOM-305 to FR-DOM-309): the format, the encryption and protection flags, macro and signature presence, the slide count and
/// size, and on request the content counts; and the operations that read more on demand.
/// </summary>
/// <remarks>
/// <para>
/// The facts are read when <c>Inspect</c> runs, from the container and the structure of the package, without parsing slide parts and without
/// reading the document properties. <see cref="ReadProperties"/>, <see cref="CheckPassword(SecretValue)"/> and <see cref="CheckWriteProtection(SecretValue)"/> read the
/// document again, each time they are called, with the <see cref="InspectOptions"/> of the inspection: a file is opened again and closed, a
/// seekable stream of the caller is read again (keep it open and unchanged), and a stream that cannot seek was copied into memory by
/// <c>Inspect</c>. A document that changed in between fails the operation with PS0553 and <see cref="CorruptDocumentException"/>.
/// </para>
/// <para>
/// An encrypted document reports its encryption flags without a password (FR-DOM-308, spec 32 FR-SEC-006); facts that the encryption hides are
/// <see langword="null"/> or <see langword="false"/>. Reading its properties needs the password when the format encrypts them
/// (spec 32 FR-SEC-007). The members are safe to read from several threads; the operations run one at a time.
/// </para>
/// </remarks>
public sealed class PresentationInfo
{
    /// <summary>Initializes the information of an inspected document.</summary>
    /// <param name="format">The format of the document.</param>
    /// <param name="container">What the container detector found, as the security half refined it.</param>
    /// <param name="isEncryptedPackage">Whether the document is an encrypted OOXML package, whose parts are all inside the encryption.</param>
    /// <param name="security">What the security half found.</param>
    /// <param name="facts">What the format inspector found.</param>
    /// <param name="source">The document, for the later operations.</param>
    /// <param name="options">The options of the inspection, for the later operations.</param>
    /// <param name="inspectors">The inspectors of the inspection, for the later operations.</param>
    /// <param name="package">What the package inspector found about the container and its parts (FR-PKG-462).</param>
    internal PresentationInfo(
        DocumentFormat format,
        EncryptedContainerInfo container,
        bool isEncryptedPackage,
        InspectionSecurityFacts security,
        PresentationFacts facts,
        InspectionSource source,
        InspectOptions options,
        InspectorTable inspectors,
        PackageInfo package)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(inspectors);
        ArgumentNullException.ThrowIfNull(package);
        Format = format;
        Container = container;
        IsEncryptedPackage = isEncryptedPackage;
        Security = security;
        Facts = facts;
        Source = source;
        Options = options;
        Inspectors = inspectors;
        Package = package;
    }

    /// <summary>
    /// Gets the format of the document, detected from its content (the file name only tells PPT, PPS and POT apart); never
    /// <see cref="DocumentFormat.Unknown"/>. An encrypted OOXML package reports <see cref="DocumentFormat.Pptx"/>, the family, because the
    /// variant is known only after decryption (spec 32 FR-SEC-001); a rights-managed document reports the family of its protected content, the same
    /// <see cref="DocumentFormat.Pptx"/> for an OOXML package and the member of the PPT family that the file name selects for a binary document (FR-SEC-201).
    /// </summary>
    public DocumentFormat Format { get; }

    /// <summary>
    /// Gets the conformance class of a PPTX-family package, read from its main part (spec 21 FR-PPTX-181), or <see langword="null"/> for the
    /// other formats and for an encrypted package. When the inspector of the format reports none, it is the class that the package inspector
    /// found from the type of the main document relationship (<see cref="PackageInfo.Conformance"/>): Strict or Transitional.
    /// </summary>
    public OoxmlConformance? Conformance => Facts.Conformance ?? PackageConformance();

    /// <summary>Gets a value indicating whether the document is encrypted, with a password or with rights management, supported or not.</summary>
    public bool IsEncrypted => Security.IsEncrypted;

    /// <summary>Gets a value indicating whether a password is needed to open the document (an open password).</summary>
    public bool IsPasswordProtected => Security.IsPasswordProtected;

    /// <summary>
    /// Gets a value indicating whether the document is protected by rights management (IRM). Such a document is reported here but does not load:
    /// reading its properties fails with PS3206 (spec 32 FR-SEC-200, FR-SEC-201).
    /// </summary>
    public bool IsIrmProtected => Security.IsIrmProtected;

    /// <summary>
    /// Gets the parameters of the password encryption, read from the descriptor without a password: kind, cipher, key size, hash, spin count and
    /// integrity presence (spec 32 FR-SEC-006); <see langword="null"/> when the document is not password encrypted, when the scheme is not supported,
    /// and for ODF encryption, which <see cref="EncryptionKind"/> does not name.
    /// </summary>
    public EncryptionInfo? Encryption => Security.Encryption;

    /// <summary>
    /// Gets a value indicating whether the document has write protection (a modify password), or <see langword="null"/> when that cannot be
    /// known without loading or decrypting it. Write protection does not restrict PowerSharp (spec 32 FR-SEC-094).
    /// </summary>
    public bool? IsWriteProtected => Security.IsWriteProtected ?? Facts.IsWriteProtected;

    /// <summary>Gets a value indicating whether the document has a VBA project; <see langword="false"/> when the encryption hides it.</summary>
    public bool HasMacros => Facts.HasMacros;

    /// <summary>
    /// Gets a value indicating whether the document has digital signatures; <see langword="false"/> when the encryption hides them. A package that has a
    /// signature structure (<see cref="PackageInfo.HasSignatures"/>) counts as signed even when the inspector of the format reports none.
    /// </summary>
    public bool HasDigitalSignatures => Security.HasSignatures ?? (Facts.HasDigitalSignatures || (Package.HasSignatures && !IsEncryptedPackage));

    /// <summary>
    /// Gets a value indicating whether the document carries sensitivity labels (spec 32 FR-SEC-188), or <see langword="null"/> when they cannot
    /// be read without the password or the format is not read for them.
    /// </summary>
    public bool? HasSensitivityLabels => Security.HasSensitivityLabels;

    /// <summary>Gets the number of slides, or <see langword="null"/> when it cannot be read without the password.</summary>
    public int? SlideCount => Facts.SlideCount;

    /// <summary>Gets the slide size, or <see langword="null"/> when it cannot be read without the password.</summary>
    public SlideSize? SlideSize => Facts.SlideSize;

    /// <summary>
    /// Gets the counts of what the document holds (FR-DOM-309), or <see langword="null"/> when <see cref="InspectOptions.IncludeContentSummary"/>
    /// was not set or the counts cannot be read without the password.
    /// </summary>
    public PresentationContentSummary? Content => Facts.Content;

    /// <summary>
    /// Gets what the package inspector found without loading the document (FR-PKG-460, FR-PKG-462): the container, its parts with their sizes and
    /// compression methods, the external relationships, the signature structure and the Zip64 and recovery flags. Nothing of the parts is read. For an
    /// encrypted package the parts are those of the compound file that wraps it, and its diagnostics are in the reporter of the inspection, not in
    /// <see cref="PackageInfo.Diagnostics"/>.
    /// </summary>
    public PackageInfo Package { get; }

    /// <summary>Gets what the container detector found: the scheme, the format family and the rejection of a scheme that cannot be handled.</summary>
    internal EncryptedContainerInfo Container { get; }

    /// <summary>Gets a value indicating whether the document is an encrypted OOXML package, whose parts are all inside the encryption.</summary>
    internal bool IsEncryptedPackage { get; }

    /// <summary>Gets what the security half found.</summary>
    internal InspectionSecurityFacts Security { get; }

    /// <summary>Gets what the format inspector found.</summary>
    internal PresentationFacts Facts { get; }

    /// <summary>Gets the document, for the later operations.</summary>
    internal InspectionSource Source { get; }

    /// <summary>Gets the options of the inspection, for the later operations.</summary>
    internal InspectOptions Options { get; }

    /// <summary>Gets the inspectors of the inspection, for the later operations.</summary>
    internal InspectorTable Inspectors { get; }

    private OoxmlConformance? PackageConformance()
    {
        if (IsEncryptedPackage || IsIrmProtected || Package.Conformance is not { } conformance || Package.OpcFormat is null)
        {
            return null;
        }

        bool pptxFamily = Format is DocumentFormat.Pptx or DocumentFormat.Pptm or DocumentFormat.Ppsx or DocumentFormat.Ppsm
            or DocumentFormat.Potx or DocumentFormat.Potm or DocumentFormat.PptxFlatXml;
        if (!pptxFamily)
        {
            return null;
        }

        return conformance == ConformanceClass.Strict ? OoxmlConformance.Strict : OoxmlConformance.Transitional;
    }

    /// <summary>
    /// Reads the document properties: core, extended and custom (FR-DOM-306). Nothing else of the document is parsed.
    /// </summary>
    /// <returns>A new, detached set of properties; editing it changes nothing in the document.</returns>
    /// <exception cref="EncryptedDocumentException">
    /// The properties are encrypted and no password was given in <see cref="InspectOptions"/> (FR-DOM-308).
    /// </exception>
    /// <exception cref="InvalidPasswordException">The properties are encrypted and every password that was given was rejected.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// No inspector reads the properties of the format (PowerPoint 95), the encryption scheme is not supported (PS3207), or the document is
    /// rights managed (PS3206).
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The inspector or the decryptor of the format is not implemented yet.</exception>
    /// <exception cref="CorruptDocumentException">The document is damaged, or changed since it was inspected (PS0553).</exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    public DocumentProperties ReadProperties()
    {
        return PresentationInspection.ReadProperties(this);
    }

    /// <summary>
    /// Checks whether <paramref name="password"/> opens the document, through the verifier of its encryption only: no package bytes are decrypted
    /// (FR-DOM-306, spec 32 FR-SEC-006).
    /// </summary>
    /// <param name="password">The password; it is not kept.</param>
    /// <returns>
    /// <see langword="true"/> when the verifier accepts the password; <see langword="false"/> when it rejects it, for a rights-managed document,
    /// and for a document that is not encrypted (<see cref="IsEncrypted"/> is <see langword="false"/>), which is not read at all then.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The encryption scheme is not supported (PS3207).</exception>
    /// <exception cref="FeatureNotSupportedException">The verifier of the scheme is not implemented yet.</exception>
    /// <exception cref="CorruptDocumentException">The encryption header is damaged (PS3208), or the document changed since it was inspected (PS0553).</exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    public bool CheckPassword(SecretValue password)
    {
        return PresentationInspection.CheckPassword(this, password);
    }

    /// <summary>Checks whether <paramref name="password"/> opens the document; see <see cref="CheckPassword(SecretValue)"/>.</summary>
    /// <param name="password">The password. It is copied into a <see cref="SecretValue"/> that is cleared before the method returns.</param>
    /// <returns>As <see cref="CheckPassword(SecretValue)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    public bool CheckPassword(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        using var secret = SecretValue.FromChars(password);
        return PresentationInspection.CheckPassword(this, secret);
    }

    /// <summary>
    /// Checks whether <paramref name="password"/> is the write-protection (modify) password of the document, against the verifier the document stores
    /// (FR-DOM-306, spec 32 section 4.6).
    /// </summary>
    /// <param name="password">The password; it is not kept.</param>
    /// <returns>
    /// <see langword="true"/> when the stored verifier accepts the password; <see langword="false"/> when it rejects it, and for a document that is
    /// known to have no write protection (<see cref="IsWriteProtected"/> is <see langword="false"/>), which is not read at all then.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">The check is not implemented yet for the format.</exception>
    /// <exception cref="CorruptDocumentException">The document is damaged, or changed since it was inspected (PS0553).</exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    public bool CheckWriteProtection(SecretValue password)
    {
        return PresentationInspection.CheckWriteProtection(this, password);
    }

    /// <summary>Checks whether <paramref name="password"/> is the write-protection password; see <see cref="CheckWriteProtection(SecretValue)"/>.</summary>
    /// <param name="password">The password. It is copied into a <see cref="SecretValue"/> that is cleared before the method returns.</param>
    /// <returns>As <see cref="CheckWriteProtection(SecretValue)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    public bool CheckWriteProtection(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        using var secret = SecretValue.FromChars(password);
        return PresentationInspection.CheckWriteProtection(this, secret);
    }
}
