// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace PowerSharp.Generators.Diagnostics;

/// <summary>The diagnostics of the generator (T40.29.05), with the numbers and texts of <c>eng/diagnostics/registry.json</c>. Each names the template in its location and in its message.</summary>
internal static class GeneratorDiagnostics
{
    private const string Category = "PowerSharp.Templates";

    public static readonly DiagnosticDescriptor TemplateUnreadable = new(
        "PS4020", "Template unreadable", "The template file {0} could not be read. Check that the file exists and is a valid presentation.", Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor DuplicateLayoutNames = new(
        "PS4021", "Duplicate layout names", "Two layouts of {1} have the same name {0} after sanitizing it for use as an identifier; the second gets a number. Rename one of the layouts in the template.", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor PlaceholderNameCollision = new(
        "PS4022", "Placeholder name collision", "Two placeholders of the layout {0} of {2} have the same name {1} after sanitizing it; the second gets a number. Rename one of the placeholders in the template.", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor TemplateTooLarge = new(
        "PS4023", "Template too large", "The template file {0} is larger than the limit of {1} bytes. Use a smaller template, or raise the limit with the property PowerSharpTemplateMaxBytes.", Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor TemplateHasNoLayouts = new(
        "PS4024", "Template has no layouts", "The template file {0} contains no layouts. Add at least one layout to the template.", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static Diagnostic Unreadable(string path)
    {
        return Diagnostic.Create(TemplateUnreadable, At(path), path);
    }

    public static Diagnostic DuplicateLayout(string path, string name)
    {
        return Diagnostic.Create(DuplicateLayoutNames, At(path), name, path);
    }

    public static Diagnostic PlaceholderCollision(string path, string layout, string name)
    {
        return Diagnostic.Create(PlaceholderNameCollision, At(path), layout, name, path);
    }

    public static Diagnostic TooLarge(string path, long maxBytes)
    {
        return Diagnostic.Create(TemplateTooLarge, At(path), path, maxBytes.ToString(CultureInfo.InvariantCulture));
    }

    public static Diagnostic NoLayouts(string path)
    {
        return Diagnostic.Create(TemplateHasNoLayouts, At(path), path);
    }

    private static Location At(string path)
    {
        return Location.Create(path, default, default);
    }
}
