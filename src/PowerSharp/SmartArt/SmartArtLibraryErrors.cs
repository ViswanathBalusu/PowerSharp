// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.SmartArt;

/// <summary>The definitions of a library entry, or the report and exception for an entry that has none.</summary>
internal static class SmartArtLibraryEntries
{
    internal static LayoutDefinition Layout(SmartArtLibrary library, SmartArtLayout layout)
    {
        ModelProperty.ThrowIfUndefined(layout, nameof(layout));
        return library.TryGetLayout(layout, out LayoutDefinition? definition) ? definition : Refuse<LayoutDefinition>("layout " + layout.ToString());
    }

    internal static ColorsDefinition Colors(SmartArtLibrary library, SmartArtColorStyle style)
    {
        ModelProperty.ThrowIfUndefined(style, nameof(style));
        return library.TryGetColors(style, out ColorsDefinition? definition) ? definition : Refuse<ColorsDefinition>("color style " + style.ToString());
    }

    internal static QuickStyleDefinition QuickStyle(SmartArtLibrary library, SmartArtQuickStyle style)
    {
        ModelProperty.ThrowIfUndefined(style, nameof(style));
        return library.TryGetQuickStyle(style, out QuickStyleDefinition? definition) ? definition : Refuse<QuickStyleDefinition>("quick style " + style.ToString());
    }

    internal static T Refuse<T>(string entry)
    {
        string message = "The SmartArt library entry " + entry + " has no definition in this build.";
        var exception = new FeatureNotSupportedException(DiagnosticDescriptors.SmartArtLibraryEntryUnavailable.Code, message);
        new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
            new Diagnostic
            {
                Code = DiagnosticDescriptors.SmartArtLibraryEntryUnavailable.Code,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
            },
            exception);
        throw exception;
    }
}
