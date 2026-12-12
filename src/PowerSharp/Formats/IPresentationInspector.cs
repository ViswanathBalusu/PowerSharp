// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Formats;

/// <summary>
/// Learns what <c>Presentation.Inspect</c> reports about a document of one format family without building the model (spec 07 FR-DOM-305,
/// FR-DOM-306, FR-DOM-309): the per-format half of the inspection contract. E21 implements it for the PPTX family (spec 21 FR-PPTX-260), E22
/// for the binary formats and E23 for the OpenDocument formats; <see cref="InspectorTable"/> lists the implementations.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PresentationInspection"/> detects the format from the content, classifies the encryption of the container and asks the security
/// half (<see cref="IInspectionSecurity"/>) before it calls an inspector, so an inspector gets a resolved format and the encryption facts in its
/// <see cref="InspectionContext"/>. An encrypted OOXML package is never given to an inspector by <see cref="Inspect"/>: its parts are inside the
/// encrypted package, and the dispatcher reports it from the container alone. Its properties reach <see cref="ReadProperties"/> as the decrypted
/// inner package, with <see cref="InspectionContext.Encryption"/> saying "not encrypted".
/// </para>
/// <para>
/// An inspector holds no state between calls and is safe to call from several threads at the same time. It reads only what it needs, within
/// the limits of <see cref="InspectionContext.Scope"/>, and does not dispose <see cref="InspectionContext.Source"/>. It reports damage as its
/// reader does (repair diagnostics, <c>CorruptDocumentException</c> through the reporter of the scope).
/// </para>
/// </remarks>
internal interface IPresentationInspector
{
    /// <summary>Gets the formats this inspector handles; never <see cref="DocumentFormat.Unknown"/>, and the list does not change.</summary>
    IReadOnlyList<DocumentFormat> Formats { get; }

    /// <summary>
    /// Reads the facts of FR-DOM-305 (and FR-DOM-309 when <see cref="InspectOptions.IncludeContentSummary"/> is set) without parsing slide parts
    /// and without reading the document properties.
    /// </summary>
    /// <param name="context">The document and the operation.</param>
    /// <returns>The facts. Facts that the format does not store, or that the encryption hides, are <see langword="null"/>.</returns>
    PresentationFacts Inspect(InspectionContext context);

    /// <summary>
    /// Reads the document properties: core, extended and custom (FR-DOM-306). It is called only when the caller asks for them, never by
    /// <see cref="Inspect"/>.
    /// </summary>
    /// <param name="context">
    /// The document and the operation. When the properties are encrypted, <see cref="InspectionContext.Password"/> holds the password that the
    /// verifier accepted; the inspector decrypts what it reads with it and does not keep it.
    /// </param>
    /// <returns>A new, detached set of properties that the caller owns.</returns>
    DocumentProperties ReadProperties(InspectionContext context);
}

/// <summary>
/// The document and the operation that an inspection call works on (spec 07 FR-DOM-305 to FR-DOM-308): what <see cref="IPresentationInspector"/>
/// and <see cref="IInspectionSecurity"/> receive.
/// </summary>
/// <remarks>
/// A context lives for one call. Its <see cref="Source"/> belongs to the dispatcher, which opens it for the call (the file again, the kept stream
/// of the caller, or the in-memory copy of a stream that cannot seek) and closes it afterwards; a callee reads it and leaves it open.
/// </remarks>
internal sealed record InspectionContext
{
    /// <summary>Initializes a context.</summary>
    /// <param name="source">The document: readable and seekable, its first byte at position 0.</param>
    /// <param name="format">The format of the document, never <see cref="DocumentFormat.Unknown"/>.</param>
    /// <param name="fileName">The file name without its directory, or <see langword="null"/> for a stream.</param>
    /// <param name="options">The options of the inspection.</param>
    /// <param name="scope">The operation: limits, diagnostics and cancellation.</param>
    /// <param name="encryption">What <see cref="EncryptedContainerDetector"/> found; <see cref="EncryptedContainerInfo.NotEncrypted"/> for a plain document.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="fileName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    internal InspectionContext(Stream source, DocumentFormat format, string? fileName, InspectOptions options, OperationScope scope, EncryptedContainerInfo encryption)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(encryption);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("The source of an inspection must be readable and seekable.", nameof(source));
        }

        Source = source;
        Format = format;
        FileName = fileName;
        Options = options;
        Scope = scope;
        Encryption = encryption;
    }

    /// <summary>Gets the document: readable and seekable, its first byte at position 0. A callee does not dispose it.</summary>
    internal Stream Source { get; init; }

    /// <summary>Gets the format of the document; for an encrypted OOXML package the family, <see cref="DocumentFormat.Pptx"/> (FR-SEC-001).</summary>
    internal DocumentFormat Format { get; init; }

    /// <summary>Gets the file name without its directory, or <see langword="null"/> for a stream. It never reaches a diagnostic with a directory.</summary>
    internal string? FileName { get; init; }

    /// <summary>Gets the options of the inspection.</summary>
    internal InspectOptions Options { get; init; }

    /// <summary>Gets the operation: limits, diagnostics and cancellation.</summary>
    internal OperationScope Scope { get; init; }

    /// <summary>Gets what <see cref="EncryptedContainerDetector"/> found, with the rejection of a scheme that cannot be handled.</summary>
    internal EncryptedContainerInfo Encryption { get; init; }

    /// <summary>
    /// Gets the password that the verifier accepted, for the call that decrypts (<see cref="IPresentationInspector.ReadProperties"/> of encrypted
    /// properties, <see cref="IInspectionSecurity.OpenDecryptedPackage"/>), or <see langword="null"/>. The dispatcher owns and disposes it; a callee
    /// does not keep it.
    /// </summary>
    internal SecretValue? Password { get; init; }
}

/// <summary>
/// The facts that a format inspector reads from the structure of a document (spec 07 FR-DOM-305, FR-DOM-309): what
/// <see cref="IPresentationInspector.Inspect"/> returns.
/// </summary>
/// <remarks>
/// The encryption flags are not here: they are the container's, found by <see cref="EncryptedContainerDetector"/> and described by
/// <see cref="IInspectionSecurity"/>. Write protection and signatures may be known to both halves; a value of the security half that is not
/// <see langword="null"/> wins.
/// </remarks>
internal sealed record PresentationFacts
{
    /// <summary>Gets the facts of a document that nothing could be read from: every nullable fact is <see langword="null"/> and every flag is <see langword="false"/>.</summary>
    internal static PresentationFacts None { get; } = new();

    /// <summary>Gets the conformance class of a PPTX-family package (FR-PPTX-181), or <see langword="null"/> for the other formats; never <see cref="OoxmlConformance.AsLoaded"/>.</summary>
    internal OoxmlConformance? Conformance { get; init; }

    /// <summary>Gets whether the document has write protection (a modify password), or <see langword="null"/> when the inspector did not read it.</summary>
    internal bool? IsWriteProtected { get; init; }

    /// <summary>Gets whether the document has a VBA project.</summary>
    internal bool HasMacros { get; init; }

    /// <summary>Gets whether the document has digital signatures.</summary>
    internal bool HasDigitalSignatures { get; init; }

    /// <summary>Gets the number of slides, or <see langword="null"/> when it cannot be read without the password.</summary>
    internal int? SlideCount { get; init; }

    /// <summary>Gets the slide size, or <see langword="null"/> when it cannot be read without the password.</summary>
    internal SlideSize? SlideSize { get; init; }

    /// <summary>Gets the content counts of FR-DOM-309, or <see langword="null"/> when they were not asked for or cannot be read.</summary>
    internal PresentationContentSummary? Content { get; init; }
}
