// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp;

/// <summary>
/// The format-independent half of the property-update contract (spec 07 FR-DOM-307, FR-DOM-308): <c>Presentation.UpdateProperties</c> runs here and
/// dispatches to the <see cref="IPropertyUpdater"/> of the format.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Update"/> runs one operation scope (the limits, diagnostics and clock of <see cref="UpdatePropertiesOptions"/>) and in it:
/// </para>
/// <list type="number">
/// <item><description>inspects the document as <c>Presentation.Inspect</c> does (<see cref="PresentationInspection.InspectCore"/>): detects the
/// format from the content, classifies the encryption and learns whether the document is signed; no slide part is parsed;</description></item>
/// <item><description>finds the updater of the format; a format without one fails with <see cref="UnsupportedFormatException"/> before anything
/// else is read;</description></item>
/// <item><description>reads the properties with the inspector of the format, as <see cref="PresentationInfo.ReadProperties"/> does, and for an
/// encrypted document first finds the password (FR-DOM-308), whatever the encryption hides: updating an encrypted file always needs it, because
/// the copy is encrypted again; a rights-managed document fails with PS3206;</description></item>
/// <item><description>applies the caller's edit to the properties, exactly once;</description></item>
/// <item><description>asks the updater to write the copy of the document with the edited properties;</description></item>
/// <item><description>reports <c>PS0722</c> when the document is signed: the properties are part of what a signature covers, so the copy no longer
/// validates (spec 07 section 8.3).</description></item>
/// </list>
/// <para>
/// When the edit or the updater throws, the output may hold a partial copy; the caller discards it. Nothing is written before the edit has run.
/// </para>
/// </remarks>
internal static class PropertyUpdater
{
    private const string SignatureDeduplicationKey = "propertyUpdateSignatureInvalidated";

    /// <summary>Updates the properties of a document (FR-DOM-307).</summary>
    /// <param name="source">The document.</param>
    /// <param name="output">The writable stream that receives the copy.</param>
    /// <param name="edit">The edit; it is called once with the properties of the document.</param>
    /// <param name="options">The validated options.</param>
    /// <param name="inspectors">The inspectors and the security half to dispatch to.</param>
    /// <param name="updaters">The updaters to dispatch to.</param>
    internal static void Update(
        InspectionSource source,
        Stream output,
        Action<DocumentProperties> edit,
        UpdatePropertiesOptions options,
        InspectorTable inspectors,
        PropertyUpdaterTable updaters)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(inspectors);
        ArgumentNullException.ThrowIfNull(updaters);
        var inspectOptions = options.ToInspectOptions();
        using var scope = new OperationScope(options.Limits, options.Diagnostics.CreateReporter(), timeProvider: options.TimeProvider);
        scope.Run(
            running =>
            {
                source.Use(running, stream => UpdateCore(source, stream, output, edit, inspectOptions, inspectors, updaters, running));
            });
    }

    /// <summary>
    /// Reports that an update invalidated a digital signature (PS0722), once per operation. The dispatcher calls it for a document that its
    /// inspection found signed; an updater that learns it itself, because the signatures were inside an encryption, calls it too.
    /// </summary>
    /// <param name="reporter">The reporter of the operation, <see cref="OperationScope.Diagnostics"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static void ReportSignatureInvalidated(DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        reporter.Report(DiagnosticDescriptors.SignatureInvalidated, deduplicationKey: SignatureDeduplicationKey);
    }

    private static bool UpdateCore(
        InspectionSource source,
        Stream stream,
        Stream output,
        Action<DocumentProperties> edit,
        InspectOptions inspectOptions,
        InspectorTable inspectors,
        PropertyUpdaterTable updaters,
        OperationScope scope)
    {
        PresentationInfo info = PresentationInspection.InspectCore(source, stream, inspectOptions, inspectors, scope);
        IPropertyUpdater updater = RequireUpdater(updaters, info.Format, scope.Diagnostics);
        var context = new InspectionContext(stream, info.Format, source.FileName, inspectOptions, scope, info.Container);
        PresentationInspection.ReadPropertiesWithin(
            info,
            context,
            requirePassword: true,
            (properties, password) =>
            {
                edit(properties);
                stream.Position = 0;
                updater.Update(context with { Source = stream, Password = password }, properties, output);
                return true;
            });

        if (info.HasDigitalSignatures)
        {
            ReportSignatureInvalidated(scope.Diagnostics);
        }

        return true;
    }

    private static IPropertyUpdater RequireUpdater(PropertyUpdaterTable updaters, DocumentFormat format, DiagnosticsReporter reporter)
    {
        if (updaters.Find(format) is { } updater)
        {
            return updater;
        }

        string message = string.Create(CultureInfo.InvariantCulture, $"PowerSharp cannot update the properties of the format {format}: no updater is registered for it.");
        var exception = new UnsupportedFormatException(FormatErrorCodes.Write, message);
        reporter.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
            },
            exception);
        return null!;
    }
}
