// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>The limits of <see cref="WorkbookLimits"/>, which the indexer of <see cref="WorkbookLimits"/> turns into an <see cref="ImportLimit"/> for a <see cref="LimitGuard"/>.</summary>
public enum WorkbookLimitKind
{
    /// <summary>The limit <see cref="WorkbookLimits.MaxCellsRead"/>.</summary>
    MaxCellsRead = 0,

    /// <summary>The limit <see cref="WorkbookLimits.MaxSharedStrings"/>.</summary>
    MaxSharedStrings = 1,

    /// <summary>The limit <see cref="WorkbookLimits.MaxStyles"/>.</summary>
    MaxStyles = 2,

    /// <summary>The limit <see cref="WorkbookLimits.MaxFormulaChars"/>.</summary>
    MaxFormulaChars = 3,
}

/// <summary>
/// The limits of workbook and CSV import (spec 31 section 8.2, FR-IMP-003, FR-IMP-500): every workbook is untrusted input, so the reader takes its limits
/// from this record and enforces them with a <see cref="LimitGuard"/> before it allocates.
/// </summary>
/// <remarks>
/// <para>
/// The defaults are those of the table in spec 31 section 8.2. A limit marked "throws" fails the import with a <see cref="ResourceLimitExceededException"/>
/// that names it (<c>WorkbookLimits.</c> and the property name, for example <c>WorkbookLimits.MaxCellsRead</c>); the formula limit ignores the formula and
/// keeps the cached value. The indexer returns that rule for a <see cref="LimitGuard"/>. The package-level limits of a workbook (entries, compression ratio,
/// XML depth) are not part of this record: they come from <see cref="ResourceLimits"/> (spec 05 and spec 06).
/// </para>
/// <para>The record is immutable; set a limit with an object initializer or a <see langword="with"/> expression, which reject values below the smallest that is meaningful.</para>
/// </remarks>
public sealed record WorkbookLimits
{

    /// <summary>Gets the limits with the defaults of spec 31 section 8.2.</summary>
    public static WorkbookLimits Default { get; } = new();

    /// <summary>Gets the most cells that one workbook import reads (default 50,000,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxCellsRead
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxCellsRead));
            field = value;
        }
    } = 50_000_000;

    /// <summary>Gets the most entries of the shared string table (default 10,000,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxSharedStrings
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxSharedStrings));
            field = value;
        }
    } = 10_000_000;

    /// <summary>Gets the most cell formats of the style table (default 65,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxStyles
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxStyles));
            field = value;
        }
    } = 65_000;

    /// <summary>Gets the most characters of one formula (default 8,192). On excess: the formula is ignored and the cached value is used.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public int MaxFormulaChars
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, nameof(MaxFormulaChars));
            field = value;
        }
    } = 8_192;

    /// <summary>Gets one limit as the <see cref="ImportLimit"/> that a <see cref="LimitGuard"/> checks: its name, its value and what happens on excess.</summary>
    /// <param name="limit">The limit, as an <see cref="Int32"/> value of <see cref="WorkbookLimitKind"/>.</param>
    /// <value>The limit rule.</value>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is not a member of <see cref="WorkbookLimitKind"/>.</exception>
    public ImportLimit this[WorkbookLimitKind limit]
    {
        get
        {
            return limit switch
            {
                WorkbookLimitKind.MaxCellsRead => Rule(nameof(MaxCellsRead), MaxCellsRead, LimitAction.Fail),
                WorkbookLimitKind.MaxSharedStrings => Rule(nameof(MaxSharedStrings), MaxSharedStrings, LimitAction.Fail),
                WorkbookLimitKind.MaxStyles => Rule(nameof(MaxStyles), MaxStyles, LimitAction.Fail),
                WorkbookLimitKind.MaxFormulaChars => Rule(nameof(MaxFormulaChars), MaxFormulaChars, LimitAction.Clamp),
                _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "The value is not a limit of WorkbookLimits."),
            };
        }
    }

    private static ImportLimit Rule(string name, long value, LimitAction onExcess, DiagnosticCode report = default)
    {
        return new ImportLimit(new LimitId(nameof(WorkbookLimits) + "." + name), value, onExcess, report);
    }
}
