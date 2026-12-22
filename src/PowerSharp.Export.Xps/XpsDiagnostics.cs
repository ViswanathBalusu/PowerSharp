// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Export.Xps.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Xps;

// The reporting of the PS28xx codes of spec 28 section 8; the descriptors are generated from the registry (T28.02.04).
internal static class XpsDiagnostics
{
    [DoesNotReturn]
    public static void ThrowNoPages(DiagnosticsReporter reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.SelectionProducesNoPages2;
        XpsExportException exception = new(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty));
        reporter.ReportAndThrow(descriptor, exception);
    }

    public static void ThrowFontMayNotBeEmbedded(DiagnosticsReporter reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.FontMayNotBeEmbedded2;
        XpsExportException exception = new(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty));
        reporter.ReportAndThrow(descriptor, exception);
    }

    public static void ReportExtensionMismatch(DiagnosticsReporter reporter)
    {
        reporter.Report(DiagnosticDescriptors.PathExtensionDoesNotMatchExplicit);
    }

    // PS2811: an option whose writer belongs to a later task.
    public static void ReportNotWritten(DiagnosticsReporter reporter, string option)
    {
        reporter.Report(DiagnosticDescriptors.XpsFeatureNotWritten, arguments: [new("option", option)], deduplicationKey: option);
    }
}
