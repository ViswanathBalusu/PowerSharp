// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>How a workbook is opened to be read (spec 31 section 3.7).</summary>
public sealed record WorkbookOpenOptions : OptionsBase
{
    /// <summary>Gets the default options.</summary>
    public static WorkbookOpenOptions Default { get; } = new();

    /// <summary>Gets the password of an encrypted workbook, or <see langword="null"/>. The caller keeps it and disposes it.</summary>
    public SecretValue? Password { get; init; }

    /// <summary>
    /// Gets a value that tells whether a formula cell for which the file has no result is calculated when it is read. Without it such a cell is empty and is reported with
    /// <c>PS3150</c>.
    /// </summary>
    public bool RecalculateMissing { get; init; } = true;

    /// <summary>
    /// Gets the width of the widest digit of the default font of the workbook in pixels at 96 DPI, which the widths of the columns are counted in, or <see langword="null"/> for
    /// 7, the width of the digits of Calibri at 11 points and Arial at 10 points.
    /// </summary>
    public int? MaximumDigitWidth { get; init; }

    /// <summary>Gets the limits of the workbook.</summary>
    public WorkbookLimits Limits { get; init; } = WorkbookLimits.Default;

    /// <summary>Gets where the reports about the workbook go, also those of parts that are read later.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <inheritdoc/>
    public override void Validate()
    {
        if (MaximumDigitWidth is < 1 or > 1_000)
        {
            ThrowInvalid(nameof(MaximumDigitWidth), FormattableString.Invariant($"The value must be from 1 to 1000, but is {MaximumDigitWidth}."));
        }

        RequireNotNull(Limits, nameof(Limits));
        RequireNotNull(Diagnostics, nameof(Diagnostics));
        Diagnostics.Validate();
    }
}

/// <summary>How the cells of a range are read.</summary>
public sealed record RangeReadOptions
{
    /// <summary>Gets a value that tells whether hidden rows and columns are read too: those that somebody hid, those of a collapsed outline and those that a filter hides.</summary>
    public bool IncludeHidden { get; init; } = true;

    /// <summary>Gets the culture of the formatted text, or <see langword="null"/> for the invariant one with English names.</summary>
    public CultureInfo? Culture { get; init; }
}

/// <summary>How CSV text is read (spec 31 FR-IMP-423).</summary>
public sealed record CsvOptions : OptionsBase
{
    /// <summary>Gets the default options.</summary>
    public static CsvOptions Default { get; } = new();

    /// <summary>Gets the delimiter, or <see langword="null"/> to take the comma, semicolon, tab or vertical bar that the first ten lines use.</summary>
    public char? Delimiter { get; init; }

    /// <summary>Gets the culture that numbers are written in, or <see langword="null"/> for the invariant one.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets the name of the worksheet.</summary>
    public string SheetName { get; init; } = "Sheet1";

    /// <summary>Gets the limits of the cells.</summary>
    public WorkbookLimits Limits { get; init; } = WorkbookLimits.Default;

    /// <summary>Gets where the reports go.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <inheritdoc/>
    public override void Validate()
    {
        if (Delimiter is '"' or '\r' or '\n')
        {
            ThrowInvalid(nameof(Delimiter), "The delimiter must not be a quotation mark or a line break.");
        }

        RequireNotNull(SheetName, nameof(SheetName));
        if (!WorksheetNames.IsValidSyntax(SheetName, out string? reason))
        {
            ThrowInvalid(nameof(SheetName), "The name is not one of a worksheet: " + reason + ".");
        }

        RequireNotNull(Limits, nameof(Limits));
        RequireNotNull(Diagnostics, nameof(Diagnostics));
        Diagnostics.Validate();
    }
}
