// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Security;

/// <summary>
/// The security half of the inspection contract (spec 07 FR-DOM-306, FR-DOM-308; spec 32 section 4.1, FR-SEC-006, FR-SEC-007, IR-SEC-003): what
/// chapter 32 contributes to <c>Presentation.Inspect</c> and to the operations of <see cref="PresentationInfo"/>. <see cref="InspectorTable"/> holds
/// the implementation; <see cref="BuiltInInspectionSecurity"/> is the built-in one, over <see cref="SecurityInspector"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every method gets an <see cref="InspectionContext"/> whose <see cref="InspectionContext.Encryption"/> was classified by
/// <see cref="EncryptedContainerDetector.Classify"/>. The dispatcher calls <see cref="Inspect"/> for every document, encrypted or not; it calls
/// <see cref="CheckPassword"/> only for a document that <see cref="Inspect"/> said is encrypted and whose scheme is not rejected, and
/// <see cref="CheckWriteProtection"/> only when write protection is not known to be absent. A call never decrypts package bytes except
/// <see cref="OpenDecryptedPackage"/>.
/// </para>
/// <para>
/// An implementation holds no state between calls, does not dispose <see cref="InspectionContext.Source"/>, restores nothing it need not (the
/// dispatcher positions the source for each callee), and never keeps or reveals a password.
/// </para>
/// </remarks>
internal interface IInspectionSecurity
{
    /// <summary>Describes the protection of a document without a password and without decrypting anything (FR-SEC-006, IR-SEC-003).</summary>
    /// <param name="context">The document and the operation.</param>
    /// <returns>The facts; never <see langword="null"/>.</returns>
    InspectionSecurityFacts Inspect(InspectionContext context);

    /// <summary>Checks an open password through the verifier of the container only (FR-DOM-306, FR-SEC-006).</summary>
    /// <param name="context">The document and the operation.</param>
    /// <param name="password">The password to check; not kept.</param>
    /// <returns><see langword="true"/> when the verifier accepts the password.</returns>
    bool CheckPassword(InspectionContext context, SecretValue password);

    /// <summary>Checks a write-protection (modify) password against the verifier that the document stores (FR-DOM-306, spec 32 section 4.6).</summary>
    /// <param name="context">The document and the operation.</param>
    /// <param name="password">The password to check; not kept.</param>
    /// <returns><see langword="true"/> when the stored verifier accepts the password.</returns>
    bool CheckWriteProtection(InspectionContext context, SecretValue password);

    /// <summary>
    /// Decrypts an encrypted OOXML package for the properties of FR-DOM-308 and returns the inner package (spec 32 section 4.2 and 4.3).
    /// </summary>
    /// <param name="context">The document and the operation; <see cref="InspectionContext.Password"/> holds the password that the verifier accepted.</param>
    /// <returns>A readable, seekable stream over the decrypted package, first byte at position 0, which the caller disposes.</returns>
    Stream OpenDecryptedPackage(InspectionContext context);
}

/// <summary>
/// What the security half learns about the protection of a document without a password (spec 32 FR-SEC-006, FR-SEC-007, FR-SEC-201, IR-SEC-003).
/// </summary>
/// <remarks>
/// A nullable member is <see langword="null"/> when the security half does not know it; the dispatcher then takes the value of the format inspector.
/// </remarks>
/// <param name="IsEncrypted">Whether the document is encrypted: with a password scheme, supported or not, or with rights management.</param>
/// <param name="IsPasswordProtected">Whether a password opens the document.</param>
/// <param name="PropertiesReadable">Whether the document properties can be read without the password (FR-SEC-007).</param>
/// <param name="IsIrmProtected">Whether the document is protected by rights management (FR-SEC-201).</param>
/// <param name="IsWriteProtected">Whether the document has write protection, or <see langword="null"/> when this half does not know.</param>
/// <param name="HasSignatures">Whether the document has digital signatures, or <see langword="null"/> when this half does not know.</param>
/// <param name="Encryption">The public description of the password encryption (FR-SEC-006), or <see langword="null"/>.</param>
/// <param name="Container">
/// The container as this half read it, when it learned more than the detector (a rejection found in the descriptor), or <see langword="null"/> to keep
/// what the detector found.
/// </param>
/// <param name="InnerFormat">
/// The format family of the content of a rights-managed document (FR-SEC-201, <see cref="SecurityInspection.InnerFormat"/>), or <see langword="null"/> when
/// the document is not rights managed or this half does not know.
/// </param>
/// <param name="HasSensitivityLabels">Whether the document carries sensitivity labels (FR-SEC-188), or <see langword="null"/> when unknown.</param>
internal sealed record InspectionSecurityFacts(
    bool IsEncrypted,
    bool IsPasswordProtected,
    bool PropertiesReadable,
    bool IsIrmProtected = false,
    bool? IsWriteProtected = null,
    bool? HasSignatures = null,
    EncryptionInfo? Encryption = null,
    EncryptedContainerInfo? Container = null,
    DocumentFormat? InnerFormat = null,
    bool? HasSensitivityLabels = null)
{
    /// <summary>Maps what <see cref="SecurityInspector.Inspect"/> found to the facts of the contract.</summary>
    /// <param name="inspection">The inspection.</param>
    /// <returns>The facts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inspection"/> is <see langword="null"/>.</exception>
    internal static InspectionSecurityFacts From(SecurityInspection inspection)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        return new InspectionSecurityFacts(
            inspection.IsEncrypted,
            inspection.IsPasswordProtected,
            inspection.PropertiesReadable,
            inspection.IsIrmProtected,
            inspection.IsWriteProtected,
            inspection.HasSignatures,
            inspection.Encryption?.ToInfo(),
            inspection.Container,
            inspection.InnerFormat,
            inspection.HasSensitivityLabels);
    }

    /// <summary>
    /// Derives the facts from what the container detector found alone: an encrypted container is password protected and its properties are not
    /// readable without the password; nothing else is known.
    /// </summary>
    /// <param name="container">What <see cref="EncryptedContainerDetector"/> found.</param>
    /// <returns>The facts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="container"/> is <see langword="null"/>.</exception>
    internal static InspectionSecurityFacts FromContainer(EncryptedContainerInfo container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return new InspectionSecurityFacts(container.IsEncrypted, container.IsEncrypted, PropertiesReadable: !container.IsEncrypted);
    }
}

/// <summary>
/// The built-in security half, registered in <see cref="InspectorTable.BuiltIn"/>: the facts and the open-password check come from
/// <see cref="SecurityInspector"/> (task T32.03.04) with <see cref="EncryptionServices.BuiltIn"/>; a package is decrypted by
/// <see cref="EncryptedPackageOpener"/> (T21.14.03); the write-protection check (story S32.04) throws <see cref="FeatureNotSupportedException"/> until it lands.
/// </summary>
internal sealed class BuiltInInspectionSecurity : IInspectionSecurity
{
    /// <summary>Gets the instance.</summary>
    internal static BuiltInInspectionSecurity Instance { get; } = new();

    /// <inheritdoc/>
    public InspectionSecurityFacts Inspect(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return InspectionSecurityFacts.From(SecurityInspector.Inspect(context.Source, context.Scope, context.FileName));
    }

    /// <inheritdoc/>
    public bool CheckPassword(InspectionContext context, SecretValue password)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SecurityInspector.CheckPassword(context.Source, context.Scope, context.FileName, password);
    }

    /// <inheritdoc/>
    public bool CheckWriteProtection(InspectionContext context, SecretValue password)
    {
        throw NotYet(context, "Checking a write-protection password", "story S32.04 (spec 32 section 4.6)");
    }

    /// <inheritdoc/>
    public Stream OpenDecryptedPackage(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        SecretValue password = context.Password ?? throw new ArgumentException("The context has no password.", nameof(context));

        // The store, and with it the plain package, lives as long as the operation (FR-SEC-009).
        BlobStore blobs = context.Scope.Register(new BlobStore(BlobStoreOptions.Default, context.Scope.Diagnostics));
        using DecryptedPackage? decrypted = EncryptedPackageOpener.TryDecrypt(context.Source, new LoadOptions { Password = password }, context.Format, blobs, context.Scope);
        return decrypted is null
            ? throw NotYet(context, "Decrypting this kind of container", "epic E32")
            : blobs.Get(decrypted.Package).OpenRead();
    }

    private static FeatureNotSupportedException NotYet(InspectionContext context, string operation, string owner)
    {
        ArgumentNullException.ThrowIfNull(context);
        string message = string.Create(CultureInfo.InvariantCulture, $"{operation} of a {context.Format} document is not implemented yet; it arrives with {owner}.");
        var exception = new FeatureNotSupportedException(FormatErrorCodes.Read, message);
        context.Scope.Diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Read,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.NotImplemented,
                Message = message,
            },
            exception);
        return exception;
    }
}
