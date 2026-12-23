// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet;

public sealed partial class ChartWorkbook
{
    private ExternalLinkResolver? _externalValues;

    /// <summary>Gets or sets a value indicating whether the cells cannot be edited: the workbook of a link (FR-CHM-344).</summary>
    internal bool IsReadOnly { get; set; }

    /// <summary>Gets or sets what is told after <see cref="DateSystem"/> was set.</summary>
    internal Action<DateSystem>? DateSystemChanged { get; set; }

    /// <summary>Gets the values of the other workbooks that formulas refer to, or <see langword="null"/> for a workbook that was not read (FR-CHM-346).</summary>
    internal ExternalLinkResolver? ExternalValues => Source is null ? null : _externalValues ??= new ExternalLinkResolver(this);

    /// <summary>Refuses an edit of a linked workbook.</summary>
    /// <exception cref="ChartWorkbookException">The workbook is read-only.</exception>
    internal void ThrowIfReadOnly()
    {
        if (IsReadOnly)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.WorkbookNotEditable;
            const string Message = "The workbook is linked, so its cells cannot be edited until it is embedded.";
            Diagnostics.ReportAndThrow(
                new Diagnostic { Code = descriptor.Code, Severity = DiagnosticSeverity.Error, Category = descriptor.Category, Message = Message },
                new ChartWorkbookException(descriptor.Code, Message));
        }
    }
}
