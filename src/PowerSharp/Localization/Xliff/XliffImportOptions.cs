// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Localization;

/// <summary>The options of XLIFF import (spec 40 section 3, FR-ENH-141).</summary>
/// <remarks>The record is immutable; change a copy with a <c>with</c> expression.</remarks>
public sealed record XliffImportOptions
{
    /// <summary>Gets the options with every default.</summary>
    public static XliffImportOptions Default { get; } = new();

    /// <summary>
    /// Gets whether the paragraphs that receive a translation get right-to-left direction when the target language is written from right to
    /// left. The default is <see langword="true"/>. A left-to-right target language changes no direction.
    /// </summary>
    public bool SetRtlDirection { get; init; } = true;

    /// <summary>
    /// Gets the limits of the import, of which it reads <see cref="EnhancementLimits.MaxXliffUnits"/> and
    /// <see cref="EnhancementLimits.MaxXliffInlineNestingDepth"/> (FR-ENH-407). The default is <see cref="EnhancementLimits.Default"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public EnhancementLimits Limits
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Limits));
            field = value;
        }
    } = EnhancementLimits.Default;

    /// <summary>
    /// Gets the limits of reading the document: its size, element depth, names, attribute values and time (spec 05 section 3.2). The default
    /// is <see cref="PowerSharp.Primitives.Limits.ResourceLimits.Server"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ResourceLimits ResourceLimits
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(ResourceLimits));
            field = value;
        }
    } = ResourceLimits.Server;

    /// <summary>
    /// Gets the diagnostics settings of the import (spec 05 section 3.1). The default is <see cref="DiagnosticsOptions.Default"/>, which
    /// discards diagnostics. A document that fails as a whole is reported here before the exception; what happens to single units is in
    /// <see cref="XliffImportResult.Issues"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public DiagnosticsOptions Diagnostics
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Diagnostics));
            field = value;
        }
    } = DiagnosticsOptions.Default;
}
