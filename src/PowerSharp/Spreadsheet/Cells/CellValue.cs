// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>The kind of value that a workbook cell holds (spec 16 section 3.15).</summary>
public enum CellValueKind
{
    /// <summary>The cell holds nothing. This is the value of <c>default(CellValue)</c>.</summary>
    Empty = 0,

    /// <summary>The cell holds a number; dates and times are numbers, serials of the date system of the workbook.</summary>
    Number = 1,

    /// <summary>The cell holds text.</summary>
    Text = 2,

    /// <summary>The cell holds a Boolean.</summary>
    Boolean = 3,

    /// <summary>The cell holds an error value.</summary>
    Error = 4,
}

/// <summary>The error values of a cell, in the order of their written forms <c>#NULL!</c>, <c>#DIV/0!</c>, <c>#VALUE!</c>, <c>#REF!</c>, <c>#NAME?</c>, <c>#NUM!</c>, <c>#N/A</c>, <c>#GETTING_DATA</c>, <c>#SPILL!</c> and <c>#CALC!</c> (spec 16 section 3.15).</summary>
public enum CellError
{
    /// <summary><c>#NULL!</c>: the intersection of two ranges that do not intersect.</summary>
    Null = 0,

    /// <summary><c>#DIV/0!</c>: a division by zero.</summary>
    Div0 = 1,

    /// <summary><c>#VALUE!</c>: an operand or argument of the wrong type.</summary>
    Value = 2,

    /// <summary><c>#REF!</c>: a reference to a cell that does not exist.</summary>
    Ref = 3,

    /// <summary><c>#NAME?</c>: an unknown name or function.</summary>
    Name = 4,

    /// <summary><c>#NUM!</c>: a number that is invalid or out of range.</summary>
    Num = 5,

    /// <summary><c>#N/A</c>: a value that is not available.</summary>
    NA = 6,

    /// <summary><c>#GETTING_DATA</c>: a value that is being fetched.</summary>
    GettingData = 7,

    /// <summary><c>#SPILL!</c>: a dynamic-array result that cannot spill.</summary>
    Spill = 8,

    /// <summary><c>#CALC!</c>: a calculation that the engine cannot do.</summary>
    Calc = 9,
}

/// <summary>
/// The value of one workbook cell (spec 16 section 3.15): nothing, a number, text, a Boolean or an error. Only the member that
/// <paramref name="Kind"/> names is meaningful; the others hold their default values when the value is made with the factory methods.
/// </summary>
/// <remarks>
/// <para>
/// The value is immutable. <c>default(CellValue)</c> is the empty value, which is what a cell holds that was never set. Use the factory methods
/// instead of the constructor, which does not check that the members agree with <paramref name="Kind"/>.
/// </para>
/// </remarks>
/// <param name="Kind">The kind of the value.</param>
/// <param name="Number">The number of a <see cref="CellValueKind.Number"/> value.</param>
/// <param name="Text">The text of a <see cref="CellValueKind.Text"/> value; <see langword="null"/> for the other kinds.</param>
/// <param name="Boolean">The Boolean of a <see cref="CellValueKind.Boolean"/> value.</param>
/// <param name="Error">The error of a <see cref="CellValueKind.Error"/> value.</param>
public readonly record struct CellValue(CellValueKind Kind, double Number, string? Text, bool Boolean, CellError Error)
{
    /// <summary>Gets the empty value: <see cref="Kind"/> is <see cref="CellValueKind.Empty"/>.</summary>
    public static CellValue Empty => default;

    /// <summary>Gets a value that tells whether <see cref="Kind"/> is <see cref="CellValueKind.Empty"/>.</summary>
    public bool IsEmpty => Kind == CellValueKind.Empty;

    /// <summary>Makes a number value.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The value.</returns>
    public static CellValue FromNumber(double number)
    {
        return new CellValue(CellValueKind.Number, number, null, false, CellError.Null);
    }

    /// <summary>Makes a text value.</summary>
    /// <param name="text">The text, which may be empty.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>; use <see cref="Empty"/> for no value.</exception>
    public static CellValue FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new CellValue(CellValueKind.Text, 0d, text, false, CellError.Null);
    }

    /// <summary>Makes a Boolean value.</summary>
    /// <param name="value">The Boolean.</param>
    /// <returns>The value.</returns>
    public static CellValue FromBoolean(bool value)
    {
        return new CellValue(CellValueKind.Boolean, 0d, null, value, CellError.Null);
    }

    /// <summary>Makes an error value.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="error"/> is not a member of <see cref="CellError"/>.</exception>
    public static CellValue FromError(CellError error)
    {
        if (!Enum.IsDefined(error))
        {
            throw new ArgumentOutOfRangeException(nameof(error), error, "The value is not a member of CellError.");
        }

        return new CellValue(CellValueKind.Error, 0d, null, false, error);
    }

    /// <summary>Gets the date and time that a number stands for.</summary>
    /// <param name="system">The date system of the workbook.</param>
    /// <returns>
    /// The date, to the millisecond, or <see langword="null"/> when the value is not a number, is negative, is past the last day of the date system (31 December 9999), or is
    /// one of the two days of the 1900 system that no calendar has: day 0 and 29 February 1900 (serial 60).
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="system"/> is not a member of <see cref="DateSystem"/>.</exception>
    public DateTime? AsDateTime(DateSystem system)
    {
        return Kind == CellValueKind.Number && DateSerial.TryToDateTime(Number, system, out DateTime date) ? date : null;
    }
}
