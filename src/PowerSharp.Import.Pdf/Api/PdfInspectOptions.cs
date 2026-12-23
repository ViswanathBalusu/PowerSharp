// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Import.Pdf;

/// <summary>The options of <see cref="PdfImporter.Inspect"/>.</summary>
public sealed record PdfInspectOptions
{
    /// <summary>Gets the default options: no password, the default limits, and no receiver of diagnostics.</summary>
    public static PdfInspectOptions Default { get; } = new();

    /// <summary>Gets the user or owner password of an encrypted file. It appears in no diagnostic, exception or result. The caller disposes it.</summary>
    public SecretValue? Password { get; init; }

    /// <summary>Gets the limits of the import.</summary>
    public PdfImportLimits Limits { get; init; } = PdfImportLimits.Default;

    /// <summary>Gets the diagnostics settings.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>Gets a text without the password.</summary>
    /// <returns>The names of the options that are set.</returns>
    public override string ToString()
    {
        return Password is null ? "PdfInspectOptions { }" : "PdfInspectOptions { Password = *** }";
    }
}
