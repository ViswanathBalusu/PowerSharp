// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The registry entry of one diagnostic code as a compiled constant: what raise sites need to build a
/// <see cref="Diagnostic"/> (spec 05 section 3.2, FR-DIA-083).
/// </summary>
/// <remarks>
/// Each assembly gets an internal <c>DiagnosticDescriptors</c> class with one static descriptor per code that the
/// registry assigns to the assembly (<c>eng/diagnostics/registry.json</c>); the registry tool generates it. Descriptors
/// exist for diagnostics (<c>PS</c>); operation errors and lint rules are described by the agent catalog.
/// </remarks>
/// <param name="Code">The code, for example <c>PS0411</c>.</param>
/// <param name="Name">The PascalCase name, for example <c>ValueClamped</c>; unique among diagnostics.</param>
/// <param name="DefaultSeverity">The severity before any override of <c>DiagnosticsOptions</c>.</param>
/// <param name="Category">The category.</param>
/// <param name="MessageTemplate">The English message template with named placeholders.</param>
/// <param name="HelpAnchor">The anchor of the code's section in <c>docs/reference/codes.md</c>, for example <c>ps0411</c>.</param>
public sealed record DiagnosticDescriptor(
    DiagnosticCode Code,
    string Name,
    DiagnosticSeverity DefaultSeverity,
    DiagnosticCategory Category,
    CompositeFormatTemplate MessageTemplate,
    string HelpAnchor);
