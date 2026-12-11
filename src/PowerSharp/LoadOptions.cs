// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Spreadsheet;
using PowerSharp.Vba;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Load</c> and <c>Presentation.LoadAsync</c> (spec 07 section 3.4).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Shared settings are composed from the
/// options types of <c>PowerSharp.Primitives</c> and are validated by <see cref="Validate"/>. The cancellation
/// token of a load is a method parameter, not an option.
/// </para>
/// </remarks>
public sealed record LoadOptions : OptionsBase
{
    /// <summary>
    /// Gets the clock of the load. Library code reads time only through it (spec 01 section 7); tests pass a fixed
    /// provider. The default is <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the format of the document, or <see langword="null"/> (the default) to detect it (spec 07 section 3.4,
    /// FR-DOM-301). Loading a path without a format takes it from the file extension; loading a stream needs it until
    /// content detection (spec 06 FR-PKG-401) is in place. <see cref="DocumentFormat.Unknown"/> and values that are not
    /// members of <see cref="DocumentFormat"/> are invalid; use <see langword="null"/> to detect.
    /// </summary>
    public DocumentFormat? Format { get; init; }

    /// <summary>
    /// Gets the seed of the deterministic identifiers that the loaded presentation allocates from now on: section,
    /// comment and field GUIDs and page creation IDs (spec 07 section 6.10, FR-DOM-006, FR-DOM-150). When
    /// <see langword="null"/> (the default) the seed is the first 16 bytes of SHA-256 over the bytes of the main part,
    /// so loading the same file twice gives the same new identifiers. Identifiers already in the file keep their values.
    /// </summary>
    public Guid? IdSeed { get; init; }

    /// <summary>
    /// Gets the options of reading the VBA project of the presentation (spec 33 IR-VBA-003). The default is
    /// <see cref="VbaReadOptions.Default"/>.
    /// </summary>
    public VbaReadOptions Vba { get; init; } = VbaReadOptions.Default;

    /// <summary>
    /// Gets the diagnostics settings of the load: the sink, severity filtering, caps, suppression, overrides, abort
    /// threshold and telemetry (spec 05 section 3.1, spec 07 section 3.4). The default is
    /// <see cref="DiagnosticsOptions.Default"/>, which discards diagnostics.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>
    /// Gets the policy of the blob store of the loaded presentation: the bytes of binary content that may stay in memory, whether
    /// the rest may go to temporary files, and where (spec 01 section 6.5, FR-ARC-041, spec 07 section 3.4). The default is
    /// <see cref="BlobStoreOptions.Default"/>.
    /// </summary>
    public BlobStoreOptions Blobs { get; init; } = BlobStoreOptions.Default;

    /// <summary>
    /// Gets how the loaded presentation holds on to the file or stream it was loaded from (spec 01 section 6.5, spec 05 section 3.6,
    /// FR-ARC-041, FR-DIA-290): <see cref="Primitives.Blobs.SourceAccess.KeepOpen"/> (the default) reads media on demand from the open
    /// source until the presentation is disposed, <see cref="Primitives.Blobs.SourceAccess.CopyToTemp"/> copies it to a temporary file
    /// and releases the original at once, and <see cref="Primitives.Blobs.SourceAccess.LoadIntoMemory"/> reads it into memory within
    /// <see cref="BlobStoreOptions.MaxInMemoryBytes"/>.
    /// </summary>
    public SourceAccess SourceAccess { get; init; } = SourceAccess.KeepOpen;

    /// <summary>
    /// Gets the font settings of the load: the font sources, the substitution and fallback rules and the default fonts that layout
    /// and rendering use for the loaded presentation (spec 12 section 3.3, FR-LYT-401, spec 07 section 3.4). The default is
    /// <see cref="FontOptions.Default"/>. The record is plain data of <c>PowerSharp.Primitives</c>; the font provider is built from
    /// it by <c>PowerSharp.Text</c>.
    /// </summary>
    public FontOptions Fonts { get; init; } = FontOptions.Default;

    /// <summary>
    /// Gets the options of the workbooks behind charts: whether a missing workbook is rebuilt from the chart caches, the culture of number formatting,
    /// when formulas recalculate and the limits of a workbook (spec 16 section 3.19, IR-CHM-005). The default is <see cref="ChartWorkbookOptions.Default"/>.
    /// </summary>
    public ChartWorkbookOptions Charts { get; init; } = ChartWorkbookOptions.Default;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/>, <see cref="Diagnostics"/>, <see cref="Blobs"/>, <see cref="Fonts"/>, <see cref="Vba"/> or <see cref="Charts"/> is <see langword="null"/>, <see cref="Format"/> is not a
    /// native document format, <see cref="SourceAccess"/> is not a member of the enumeration, or a composed options value is
    /// invalid; for <see cref="Diagnostics"/> the <see cref="ArgumentException.ParamName"/> is <c>Diagnostics</c>.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        if (Format is { } format && (format == DocumentFormat.Unknown || !Enum.IsDefined(format)))
        {
            ThrowInvalid(nameof(Format), FormattableString.Invariant($"The format must be a native document format, but is {format}; use null to detect the format."));
        }

        RequireNotNull(Diagnostics, nameof(Diagnostics));
        try
        {
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Diagnostics), "Diagnostics is invalid: " + exception.Message);
        }

        RequireNotNull(Blobs, nameof(Blobs));
        try
        {
            Blobs.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Blobs), "Blobs is invalid: " + exception.Message);
        }

        if (!Enum.IsDefined(SourceAccess))
        {
            ThrowInvalid(nameof(SourceAccess), FormattableString.Invariant($"The source access must be KeepOpen, CopyToTemp or LoadIntoMemory, but is {(int)SourceAccess}."));
        }

        RequireNotNull(Fonts, nameof(Fonts));
        try
        {
            Fonts.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Fonts), "Fonts is invalid: " + exception.Message);
        }

        RequireNotNull(Vba, nameof(Vba));
        RequireNotNull(Charts, nameof(Charts));
    }
}
