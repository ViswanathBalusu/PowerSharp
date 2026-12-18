// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp;

/// <summary>
/// The format-independent half of the inspection contract (spec 07 FR-DOM-305 to FR-DOM-309): <c>Presentation.Inspect</c> and the operations of
/// <see cref="PresentationInfo"/> run here and dispatch to the format inspectors and the security half of an <see cref="InspectorTable"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Inspect"/> runs one operation scope (the limits, diagnostics and clock of <see cref="InspectOptions"/>) and in it:
/// </para>
/// <list type="number">
/// <item><description>inspects the package with <see cref="PackageInspector"/> (FR-PKG-462), which detects the format from the content as
/// <see cref="FormatDetector"/> does (the file name only tells PPT, PPS and POT apart) and lists the parts, relationships and signature structure
/// without reading part content; the result is <see cref="PresentationInfo.Package"/>;
/// content that is no presentation fails with <see cref="UnsupportedFormatException"/>;</description></item>
/// <item><description>classifies the encryption of an encrypted OOXML package, an encrypted PPT and an ODF package with
/// <see cref="EncryptedContainerDetector.Classify"/>, which never rejects: a scheme that cannot be handled is reported by the flags, and the
/// operations that need it throw its rejection;</description></item>
/// <item><description>asks the security half (<see cref="IInspectionSecurity.Inspect"/>) for the protection facts;</description></item>
/// <item><description>asks the inspector of the format (<see cref="IPresentationInspector.Inspect"/>) for the facts of the structure, except for an
/// encrypted OOXML package, whose parts are all encrypted, and for a format without an inspector (PowerPoint 95), which are reported by their
/// container alone.</description></item>
/// </list>
/// <para>
/// No step builds the model or reads the properties. The later operations open the document again (<see cref="InspectionSource"/>), each in a scope
/// of its own. Encrypted properties (FR-DOM-308) need the password: it is resolved from <see cref="InspectOptions.Password"/> and
/// <see cref="InspectOptions.PasswordProvider"/> by <see cref="PasswordResolution.Unlock"/>, verified by the security half, and handed to the
/// inspector (or, for an encrypted OOXML package, to <see cref="IInspectionSecurity.OpenDecryptedPackage"/>, whose plain package then goes to the
/// inspector of its format).
/// </para>
/// </remarks>
internal static class PresentationInspection
{
    /// <summary>Inspects a document (FR-DOM-305).</summary>
    /// <param name="source">The document.</param>
    /// <param name="options">The validated options.</param>
    /// <param name="inspectors">The inspectors to dispatch to.</param>
    /// <returns>The information.</returns>
    internal static PresentationInfo Inspect(InspectionSource source, InspectOptions options, InspectorTable inspectors)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(inspectors);
        return Run(options, scope => source.Use(scope, stream => InspectCore(source, stream, options, inspectors, scope)));
    }

    /// <summary>Reads the properties of an inspected document (FR-DOM-306, FR-DOM-308).</summary>
    /// <param name="info">The information of the document.</param>
    /// <returns>A new, detached set of properties.</returns>
    internal static DocumentProperties ReadProperties(PresentationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return RunOn(info, context => ReadPropertiesCore(info, context));
    }

    /// <summary>Checks an open password through the verifier only (FR-DOM-306, FR-SEC-006).</summary>
    /// <param name="info">The information of the document.</param>
    /// <param name="password">The password.</param>
    /// <returns>Whether the verifier accepts it; <see langword="false"/> for a document that is not encrypted, without reading it.</returns>
    internal static bool CheckPassword(PresentationInfo info, SecretValue password)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(password);
        if (!info.IsEncrypted)
        {
            return false;
        }

        return RunOn(info, context =>
        {
            EncryptedContainerDetector.ThrowIfRejected(context.Encryption, context.Scope.Diagnostics);
            return info.Inspectors.Security.CheckPassword(context, password);
        });
    }

    /// <summary>Checks a write-protection password (FR-DOM-306).</summary>
    /// <param name="info">The information of the document.</param>
    /// <param name="password">The password.</param>
    /// <returns>Whether the stored verifier accepts it; <see langword="false"/> for a document known to have no write protection.</returns>
    internal static bool CheckWriteProtection(PresentationInfo info, SecretValue password)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(password);
        if (info.IsWriteProtected == false)
        {
            return false;
        }

        return RunOn(info, context => info.Inspectors.Security.CheckWriteProtection(context, password));
    }

    /// <summary>
    /// Maps the format that content detection found to a native format: the presentation formats map to themselves, the flat OPC form to
    /// <see cref="DocumentFormat.PptxFlatXml"/>, and an encrypted container to its family; anything else has no native format.
    /// </summary>
    /// <param name="detected">The detected format.</param>
    /// <param name="encryption">What the container detector found, which names the family of an encrypted container.</param>
    /// <returns>The native format, or <see cref="DocumentFormat.Unknown"/> when the content is not a presentation.</returns>
    internal static DocumentFormat ToDocumentFormat(DetectedFormat detected, EncryptedContainerInfo encryption)
    {
        ArgumentNullException.ThrowIfNull(encryption);
        return detected switch
        {
            DetectedFormat.Pptx => DocumentFormat.Pptx,
            DetectedFormat.Pptm => DocumentFormat.Pptm,
            DetectedFormat.Ppsx => DocumentFormat.Ppsx,
            DetectedFormat.Ppsm => DocumentFormat.Ppsm,
            DetectedFormat.Potx => DocumentFormat.Potx,
            DetectedFormat.Potm => DocumentFormat.Potm,
            DetectedFormat.FlatOpcPresentation => DocumentFormat.PptxFlatXml,
            DetectedFormat.Ppt => DocumentFormat.Ppt,
            DetectedFormat.Pps => DocumentFormat.Pps,
            DetectedFormat.Pot => DocumentFormat.Pot,
            DetectedFormat.Ppt95 => DocumentFormat.Ppt95,
            DetectedFormat.Odp => DocumentFormat.Odp,
            DetectedFormat.Otp => DocumentFormat.Otp,
            DetectedFormat.Fodp => DocumentFormat.Fodp,
            DetectedFormat.EncryptedOoxml => encryption.Format ?? DocumentFormat.Pptx,
            DetectedFormat.EncryptedPpt => encryption.Format ?? DocumentFormat.Ppt,
            _ => DocumentFormat.Unknown,
        };
    }

    /// <summary>
    /// Inspects a document inside an operation scope that the caller owns (FR-DOM-305): what <see cref="Inspect"/> does within its scope, for the
    /// operations that start with an inspection and go on in the same scope (<c>UpdateProperties</c>, FR-DOM-307).
    /// </summary>
    /// <param name="source">The document, whose <see cref="InspectionSource.Use{T}"/> gave <paramref name="stream"/>.</param>
    /// <param name="stream">The document, readable and seekable.</param>
    /// <param name="options">The validated options.</param>
    /// <param name="inspectors">The inspectors to dispatch to.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The information.</returns>
    internal static PresentationInfo InspectCore(InspectionSource source, Stream stream, InspectOptions options, InspectorTable inspectors, OperationScope scope)
    {
        // FR-PKG-462: the package-level facts come from the package inspector, which reads the directory and the relationships parts only and
        // classifies the content as the format detector does. A package that is not a presentation fails below, as before.
        PackageInfo package = PackageInspector.InspectWithin(stream, scope, source.FileName, ZipRecoveryMode.OnFailure);
        EncryptedContainerInfo encryption = package.Format is DetectedFormat.EncryptedOoxml or DetectedFormat.EncryptedPpt or DetectedFormat.Odp or DetectedFormat.Otp
            ? EncryptedContainerDetector.Classify(Rewound(stream), scope, source.FileName)
            : EncryptedContainerInfo.NotEncrypted;
        DocumentFormat format = ToDocumentFormat(package.Format, encryption);
        bool isEncryptedPackage = package.Format == DetectedFormat.EncryptedOoxml;
        var context = new InspectionContext(Rewound(stream), format, source.FileName, options, scope, encryption);
        InspectionSecurityFacts? security = null;
        if (format == DocumentFormat.Unknown)
        {
            // FR-SEC-201: a rights-managed compound file need not look like a presentation to the detector, and Inspect reports it without
            // throwing. Its content is all inside the protection, like an encrypted package; it is reported as the family of the content that the security half
            // names (the PPTX family for an OOXML package, the PPT family for a binary document), and as the PPTX family when it names none.
            if (package.Container == ContainerKind.Cfb)
            {
                security = inspectors.Security.Inspect(context);
            }

            if (security is not { IsIrmProtected: true })
            {
                ThrowNotAPresentation(package.Format, scope.Diagnostics);
            }

            format = security.InnerFormat ?? DocumentFormat.Pptx;
            isEncryptedPackage = true;
            context = context with { Format = format };
        }

        security ??= inspectors.Security.Inspect(context with { Source = Rewound(stream) });
        EncryptedContainerInfo container = security.Container ?? encryption;
        context = context with { Encryption = container };

        PresentationFacts facts = PresentationFacts.None;
        if (!isEncryptedPackage && !security.IsIrmProtected && inspectors.Find(format) is { } inspector)
        {
            _ = Rewound(stream);
            facts = inspector.Inspect(context);
        }

        if (!options.IncludeContentSummary && facts.Content is not null)
        {
            facts = facts with { Content = null };
        }

        return new PresentationInfo(format, container, isEncryptedPackage, security, facts, source, options, inspectors, package);
    }

    private static DocumentProperties ReadPropertiesCore(PresentationInfo info, InspectionContext context)
    {
        return ReadPropertiesWithin(info, context, requirePassword: false, static (properties, _) => properties);
    }

    /// <summary>
    /// Reads the properties of an inspected document inside an operation scope that the caller owns and hands them to <paramref name="use"/>
    /// together with the password that unlocked the document (FR-DOM-306, FR-DOM-308). The password stays valid until <paramref name="use"/> returns
    /// and is disposed then.
    /// </summary>
    /// <typeparam name="TResult">The result of <paramref name="use"/>.</typeparam>
    /// <param name="info">The information of the document.</param>
    /// <param name="context">The document and the operation; its source is positioned by the callee.</param>
    /// <param name="requirePassword">
    /// Whether an encrypted document needs its password even when its properties are readable without it (FR-DOM-308: updating an encrypted file
    /// requires the password, because the copy is encrypted again).
    /// </param>
    /// <param name="use">Receives the new, detached properties and the verified password, or <see langword="null"/> when none was needed.</param>
    /// <returns>The result of <paramref name="use"/>.</returns>
    internal static TResult ReadPropertiesWithin<TResult>(
        PresentationInfo info,
        InspectionContext context,
        bool requirePassword,
        Func<DocumentProperties, SecretValue?, TResult> use)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(use);
        InspectorTable inspectors = info.Inspectors;
        if (info.IsIrmProtected)
        {
            ThrowIrmProtected(context.Scope.Diagnostics);
        }

        if (info.Security.PropertiesReadable && !(requirePassword && info.IsEncrypted))
        {
            return use(RequireInspector(inspectors, context).ReadProperties(context), null);
        }

        // FR-DOM-308: encrypted properties need the password. The scheme must be one that can be handled; then the password comes from the
        // options and the verifier of the security half decides, before anything is decrypted (FR-SEC-004).
        OperationScope scope = context.Scope;
        EncryptedContainerDetector.ThrowIfRejected(context.Encryption, scope.Diagnostics);
        using SecretValue password = PasswordResolution.Unlock(
            info.Options.ToPasswordOptions(),
            info.Format,
            scope,
            candidate => inspectors.Security.CheckPassword(context with { Source = Rewound(context.Source) }, candidate));
        DocumentProperties properties = ReadUnlockedProperties(info, context, password);
        return use(properties, password);
    }

    private static DocumentProperties ReadUnlockedProperties(PresentationInfo info, InspectionContext context, SecretValue password)
    {
        InspectorTable inspectors = info.Inspectors;
        OperationScope scope = context.Scope;
        InspectionContext unlocked = context with { Source = Rewound(context.Source), Password = password };
        if (!info.IsEncryptedPackage)
        {
            return RequireInspector(inspectors, unlocked).ReadProperties(unlocked);
        }

        using Stream package = inspectors.Security.OpenDecryptedPackage(unlocked);
        if (!package.CanRead || !package.CanSeek)
        {
            throw new InvalidOperationException("The decrypted package must be readable and seekable.");
        }

        DetectionResult detection = FormatDetector.Detect(Rewound(package), fileName: null, scope);
        DocumentFormat format = detection.Format is DetectedFormat.EncryptedOoxml or DetectedFormat.EncryptedPpt
            ? DocumentFormat.Unknown
            : ToDocumentFormat(detection.Format, EncryptedContainerInfo.NotEncrypted);
        if (format == DocumentFormat.Unknown)
        {
            ThrowNotAPresentation(detection.Format, scope.Diagnostics);
        }

        var inner = new InspectionContext(Rewound(package), format, context.FileName, context.Options, scope, EncryptedContainerInfo.NotEncrypted);
        return RequireInspector(inspectors, inner).ReadProperties(inner);
    }

    private static IPresentationInspector RequireInspector(InspectorTable inspectors, InspectionContext context)
    {
        if (inspectors.Find(context.Format) is { } inspector)
        {
            _ = Rewound(context.Source);
            return inspector;
        }

        string message = string.Create(CultureInfo.InvariantCulture, $"PowerSharp cannot read the properties of the format {context.Format}: no inspector is registered for it.");
        var exception = new UnsupportedFormatException(FormatErrorCodes.Read, message);
        context.Scope.Diagnostics.ReportAndThrow(Error(message, DiagnosticCategory.Compatibility), exception);
        return null!;
    }

    [DoesNotReturn]
    private static void ThrowNotAPresentation(DetectedFormat detected, DiagnosticsReporter reporter)
    {
        string message = detected == DetectedFormat.Unknown
            ? "The content is not a presentation format that PowerSharp reads: detection recognized no format."
            : string.Create(CultureInfo.InvariantCulture, $"The content is {detected}, not a presentation format that PowerSharp reads.");
        var exception = new UnsupportedFormatException(FormatErrorCodes.Read, message);
        reporter.ReportAndThrow(Error(message, DiagnosticCategory.Compatibility), exception);
    }

    [DoesNotReturn]
    private static void ThrowIrmProtected(DiagnosticsReporter reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.IRMProtectedDocumentNotSupported;
        const string Message = "The document is protected by rights management (IRM) and needs a rights-management client; PowerSharp does not open it.";
        var exception = new UnsupportedFormatException(descriptor.Code, Message);
        reporter.ReportAndThrow(
            new Diagnostic { Code = descriptor.Code, Severity = DiagnosticSeverity.Error, Category = descriptor.Category, Message = Message },
            exception);
    }

    private static Diagnostic Error(string message, DiagnosticCategory category)
    {
        return new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = category,
            Message = message,
        };
    }

    private static T RunOn<T>(PresentationInfo info, Func<InspectionContext, T> operation)
    {
        return Run(
            info.Options,
            scope => info.Source.Use(
                scope,
                stream => operation(new InspectionContext(stream, info.Format, info.Source.FileName, info.Options, scope, info.Container))));
    }

    private static T Run<T>(InspectOptions options, Func<OperationScope, T> operation)
    {
        using var scope = new OperationScope(options.Limits, options.Diagnostics.CreateReporter(), timeProvider: options.TimeProvider);
        return scope.Run(operation);
    }

    private static Stream Rewound(Stream stream)
    {
        stream.Position = 0;
        return stream;
    }
}
