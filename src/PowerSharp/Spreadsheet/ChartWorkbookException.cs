// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The base of the exceptions of the workbook model (spec 16 section 8.2, FR-CHM-323, IR-CHM-004). They are thrown only for caller errors and
/// under the circular-reference policy of FR-CHM-321; every other problem in a loaded file is a diagnostic.
/// </summary>
/// <remarks>
/// <para>
/// The exception carries the registered code of the failure (<see cref="PowerSharpException.Code"/>) and, when there is one, the cell the failure
/// is about as text in A1 notation with its worksheet, for example <c>Sheet1!B2</c> or <c>'My sheet'!B2</c>. The four subclasses replace the
/// inventoried <c>CellInvalidFormulaException</c>, <c>CellInvalidReferenceException</c>, <c>CellUnsupportedDataException</c> and
/// <c>CellCircularReferenceException</c>. Text that comes from a document (a sheet name, a formula) must be passed through
/// <see cref="MessageText.Sanitize(string?)"/> by the code that builds a message; the subclasses do that for the cell reference they are given.
/// </para>
/// </remarks>
public class ChartWorkbookException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure. It must not be <c>default</c>.</param>
    /// <param name="message">The message, on one line.</param>
    /// <param name="cellReference">The cell the failure is about as A1 text with its worksheet, or <see langword="null"/> when there is none.</param>
    /// <param name="location">Where in the source the failure was found, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public ChartWorkbookException(DiagnosticCode code, string message, string? cellReference = null, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(code, message, location, innerException)
    {
        CellReference = cellReference;
    }

    /// <summary>Gets the cell that the failure is about as A1 text with its worksheet, or <see langword="null"/> when there is none.</summary>
    public string? CellReference { get; }

    /// <summary>Appends the cell to a message when there is one.</summary>
    internal static string WithCell(string message, string? cellReference)
    {
        return string.IsNullOrEmpty(cellReference)
            ? message
            : message + " (cell " + MessageText.Sanitize(cellReference) + ")";
    }
}

/// <summary>
/// The exception thrown when formula text is not valid, is longer than <see cref="ChartWorkbookOptions.MaxFormulaLength"/>, is nested deeper
/// than <see cref="ChartWorkbookOptions.MaxEvaluationDepth"/>, or calls a function with more than 255 arguments (FR-CHM-300). It carries the
/// code PS1620.
/// </summary>
public sealed class FormulaSyntaxException : ChartWorkbookException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="position">The zero-based offset in the formula text of the first offending character.</param>
    /// <param name="reason">What is wrong, on one line; text taken from the formula must already be sanitized.</param>
    /// <param name="cellReference">The cell whose formula is invalid as A1 text with its worksheet, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    public FormulaSyntaxException(int position, string reason, string? cellReference = null)
        : base(SpreadsheetDiagnostics.FormulaSyntaxCode, BuildMessage(position, reason, cellReference), cellReference)
    {
        Position = position;
    }

    /// <summary>Gets the zero-based offset in the formula text of the first offending character.</summary>
    public int Position { get; }

    private static string BuildMessage(int position, string reason, string? cellReference)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentException.ThrowIfNullOrEmpty(reason);
        return WithCell(string.Create(CultureInfo.InvariantCulture, $"Invalid formula at position {position}: {reason}."), cellReference);
    }
}

/// <summary>
/// The exception thrown when reference text is malformed or lies outside the grid of columns A to XFD and rows 1 to 1,048,576 (FR-CHM-301).
/// It carries the code PS1602, the nearest registered code until a code of its own is registered (spec 16 section 8.1 reserves PS1619 and PS1621).
/// </summary>
public sealed class InvalidCellReferenceException : ChartWorkbookException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="referenceText">The reference text that is invalid; it is sanitized for the message.</param>
    /// <param name="reason">What is wrong with it, on one line.</param>
    /// <param name="cellReference">The cell whose formula holds the reference, or <see langword="null"/> when the text is not in a cell.</param>
    /// <exception cref="ArgumentNullException"><paramref name="referenceText"/> or <paramref name="reason"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    public InvalidCellReferenceException(string referenceText, string reason, string? cellReference = null)
        : base(SpreadsheetDiagnostics.InvalidValueCode, BuildMessage(referenceText, reason, cellReference), cellReference)
    {
    }

    private static string BuildMessage(string referenceText, string reason, string? cellReference)
    {
        ArgumentNullException.ThrowIfNull(referenceText);
        ArgumentException.ThrowIfNullOrEmpty(reason);
        return WithCell("Invalid cell reference '" + MessageText.Sanitize(referenceText) + "': " + reason + ".", cellReference);
    }
}

/// <summary>
/// The exception thrown when a cell is given a value it cannot hold: NaN, an infinity, text over 32,767 UTF-16 code units, a date outside the
/// date system, or a value of another type (FR-CHM-276). The cell is left unchanged. It carries the code PS1602, the nearest registered code until
/// a code of its own is registered (spec 16 section 8.1 reserves PS1619 and PS1621).
/// </summary>
public sealed class UnsupportedCellValueException : ChartWorkbookException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="valueType">The type of the rejected value, or <see langword="null"/> when the value was <see langword="null"/> or has no type to name.</param>
    /// <param name="reason">Why the cell cannot hold the value, on one line.</param>
    /// <param name="cellReference">The cell that was to be set as A1 text with its worksheet, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    public UnsupportedCellValueException(Type? valueType, string reason, string? cellReference = null)
        : base(SpreadsheetDiagnostics.InvalidValueCode, BuildMessage(valueType, reason, cellReference), cellReference)
    {
        ValueType = valueType;
    }

    /// <summary>Gets the type of the rejected value, or <see langword="null"/> when the value was <see langword="null"/> or has no type to name.</summary>
    public Type? ValueType { get; }

    private static string BuildMessage(Type? valueType, string reason, string? cellReference)
    {
        ArgumentException.ThrowIfNullOrEmpty(reason);
        string subject = valueType is null ? "The cell cannot hold this value" : "The cell cannot hold a value of type " + MessageText.Sanitize(valueType.FullName ?? valueType.Name);
        return WithCell(subject + ": " + reason + ".", cellReference);
    }
}

/// <summary>
/// The exception thrown by a recalculation that finds a circular reference while
/// <see cref="ChartWorkbookOptions.ThrowOnCircularReference"/> is <see langword="true"/> (FR-CHM-321). Every value of the workbook is left
/// unchanged. It carries the code PS1611.
/// </summary>
public sealed class FormulaCircularReferenceException : ChartWorkbookException
{
    /// <summary>The most references of the cycle that the message lists.</summary>
    private const int MaxListedCells = 8;

    private readonly ReadOnlyCollection<string> _cycle;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="cycle">One cycle as worksheet-qualified A1 references, in the order of the dependency; it must not be empty and is copied.</param>
    /// <param name="cellReference">The cell the failure is about, or <see langword="null"/> to take the first cell of the cycle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cycle"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="cycle"/> is empty or holds <see langword="null"/>.</exception>
    public FormulaCircularReferenceException(IReadOnlyList<string> cycle, string? cellReference = null)
        : this(Copy(cycle), cellReference)
    {
    }

    private FormulaCircularReferenceException(string[] cycle, string? cellReference)
        : base(SpreadsheetDiagnostics.CircularReferenceCode, BuildMessage(cycle), cellReference ?? cycle[0])
    {
        _cycle = Array.AsReadOnly(cycle);
    }

    /// <summary>Gets one cycle as worksheet-qualified A1 references, in the order of the dependency.</summary>
    public IReadOnlyList<string> Cycle => _cycle;

    private static string[] Copy(IReadOnlyList<string> cycle)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        if (cycle.Count == 0)
        {
            throw new ArgumentException("A cycle holds at least one cell.", nameof(cycle));
        }

        string[] copy = new string[cycle.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            copy[i] = cycle[i] ?? throw new ArgumentException("A cycle holds no null entry.", nameof(cycle));
        }

        return copy;
    }

    private static string BuildMessage(string[] cycle)
    {
        int listed = Math.Min(cycle.Length, MaxListedCells);
        string[] parts = new string[listed];
        for (int i = 0; i < listed; i++)
        {
            parts[i] = MessageText.Sanitize(cycle[i]);
        }

        string path = string.Join(" -> ", parts);
        if (cycle.Length > listed)
        {
            path += " -> " + MessageText.Ellipsis;
        }
        else
        {
            path += " -> " + parts[0];
        }

        return string.Create(CultureInfo.InvariantCulture, $"Circular reference through {cycle.Length} cell(s): {path}.");
    }
}
