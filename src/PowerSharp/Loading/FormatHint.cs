// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// Settles the format of a load from <see cref="LoadOptions.Format"/> and the format that content detection found (spec 07 section 3.4,
/// FR-DOM-301): the detected format wins, and a hint that differs from it is reported as PS0719.
/// </summary>
/// <remarks>
/// <para>
/// The hint is for input that detection cannot place, and for the choice between formats of one structure. So:
/// </para>
/// <list type="bullet">
/// <item><description>Without a hint the detected format is used.</description></item>
/// <item><description>When detection found nothing (<see cref="DetectedFormat.Unknown"/>), or only an encrypted container whose format is known after decryption (<see cref="DetectedFormat.EncryptedOoxml"/> and <see cref="DetectedFormat.EncryptedPpt"/>), the hint is used and nothing is reported, because there is nothing to contradict.</description></item>
/// <item><description>When the hint equals the detected format nothing is reported.</description></item>
/// <item><description>When the hint is another format, the detected format is used and PS0719 (warning) is reported. A document that detection recognizes but that is not a presentation, such as a Word document, is the detected format <see cref="DocumentFormat.Unknown"/>, so the load stops with an unsupported format and does not trust the hint.</description></item>
/// <item><description><see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> and <see cref="DocumentFormat.Pot"/> are one structure that content cannot tell apart (spec 06 FR-PKG-409); between them the hint is the extension's stand-in and is used without a report.</description></item>
/// </list>
/// <para>
/// Under <see cref="RepairPolicy.Strict"/> the PS0719 warning fails the load like every warning of spec 07 section 8.1 that the section
/// does not exempt (<see cref="RepairingDiagnosticsSink"/>).
/// </para>
/// </remarks>
internal static class FormatHint
{
    private const string DeduplicationKey = "formatHintMismatch";

    /// <summary>
    /// Maps the format that content detection found to the format of a load.
    /// </summary>
    /// <param name="detected">The detected format.</param>
    /// <returns>
    /// The native format; <see cref="DocumentFormat.Unknown"/> for a recognized input that is not a presentation; <see langword="null"/> when
    /// detection found nothing or only an encrypted container, so that the format is not known from the content.
    /// </returns>
    internal static DocumentFormat? FromDetected(DetectedFormat detected)
    {
        return detected switch
        {
            DetectedFormat.Unknown or DetectedFormat.EncryptedOoxml or DetectedFormat.EncryptedPpt => null,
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
            _ => DocumentFormat.Unknown,
        };
    }

    /// <summary>Settles the format of a load from the hint and the result of content detection.</summary>
    /// <param name="hint"><see cref="LoadOptions.Format"/>, or <see langword="null"/> to detect.</param>
    /// <param name="detection">What <c>FormatDetector</c> found.</param>
    /// <param name="reporter">The reporter of the load, which receives PS0719.</param>
    /// <returns>The format to load; <see cref="DocumentFormat.Unknown"/> when neither the hint nor the content names a presentation format.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="detection"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static DocumentFormat Resolve(DocumentFormat? hint, DetectionResult detection, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(detection);
        return Resolve(hint, FromDetected(detection.Format), reporter);
    }

    /// <summary>Settles the format of a load from the hint and the detected format.</summary>
    /// <param name="hint"><see cref="LoadOptions.Format"/>, or <see langword="null"/> to detect.</param>
    /// <param name="detected">The detected format as <see cref="FromDetected"/> returns it: <see langword="null"/> when nothing was detected.</param>
    /// <param name="reporter">The reporter of the load, which receives PS0719.</param>
    /// <returns>The format to load; <see cref="DocumentFormat.Unknown"/> when neither the hint nor the content names a presentation format.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static DocumentFormat Resolve(DocumentFormat? hint, DocumentFormat? detected, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        DocumentFormat? given = hint is { } value && value != DocumentFormat.Unknown ? value : null;

        if (detected is not { } actual)
        {
            return given ?? DocumentFormat.Unknown;
        }

        if (given is not { } expected || expected == actual)
        {
            return actual;
        }

        if (IsSameStructure(expected, actual))
        {
            return expected;
        }

        ReportMismatch(expected, actual, reporter);
        return actual;
    }

    /// <summary>Tells whether two formats are the binary PowerPoint structure that content cannot tell apart.</summary>
    private static bool IsSameStructure(DocumentFormat first, DocumentFormat second)
    {
        return IsBinaryFamily(first) && IsBinaryFamily(second);
    }

    private static bool IsBinaryFamily(DocumentFormat format)
    {
        return format is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot;
    }

    private static void ReportMismatch(DocumentFormat hint, DocumentFormat detected, DiagnosticsReporter reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.FormatHintMismatch;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        string hintName = hint.ToString();
        string detectedName = detected == DocumentFormat.Unknown ? "not a presentation format" : detected.ToString();
        string template = descriptor.MessageTemplate.Template;
        string message = (template.EndsWith('.') ? template[..^1] : template)
            + (detected == DocumentFormat.Unknown
                ? " (the hint is " + hintName + ", but the content is " + detectedName + ")."
                : " (the hint is " + hintName + ", the content is " + detectedName + "); the detected format is used.");
        reporter.Report(
            new Diagnostic
            {
                Code = descriptor.Code,
                Severity = descriptor.DefaultSeverity,
                Category = descriptor.Category,
                Message = message,
                Arguments =
                [
                    new KeyValuePair<string, string>("hint", hintName),
                    new KeyValuePair<string, string>("detected", detected.ToString()),
                ],
            },
            DeduplicationKey);
    }
}
