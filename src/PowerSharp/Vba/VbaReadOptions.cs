// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>
/// Options of reading a VBA project (spec 33 section 3.2, IR-VBA-003). They are composed into
/// <see cref="LoadOptions.Vba"/> and are accepted by <c>VbaProject.FromBinary</c>.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. Reading never compiles or runs VBA (FR-VBA-182).
/// Every value of <see cref="AnalyzeOnLoad"/> is valid, so the record has nothing to validate; <see cref="LoadOptions.Validate"/>
/// only checks that the composed value is not <see langword="null"/>.
/// </remarks>
/// <param name="AnalyzeOnLoad">
/// Whether the static macro risk scan runs as soon as the project is loaded instead of on the first call of
/// <c>VbaProject.Analyze</c>. The default is <see langword="false"/>: loading a presentation does not parse or scan
/// the project (NFR-VBA-003).
/// </param>
public sealed record VbaReadOptions(bool AnalyzeOnLoad = false)
{
    /// <summary>Gets the default read options: no analysis on load.</summary>
    public static VbaReadOptions Default { get; } = new();
}
