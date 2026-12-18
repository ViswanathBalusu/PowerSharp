// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The 10 P1 logical and information functions of spec 16 section 6.11.8 (FR-CHM-308): <c>IFERROR</c>, <c>IFNA</c>, <c>ISBLANK</c>,
/// <c>ISNUMBER</c>, <c>ISTEXT</c>, <c>ISLOGICAL</c>, <c>ISERROR</c>, <c>ISERR</c>, <c>ISNA</c> and <c>NA</c>. <see cref="Register"/> binds them to
/// <see cref="FunctionBindings"/>.
/// </summary>
/// <remarks>
/// <para>
/// <c>IFERROR</c> and <c>IFNA</c> evaluate their second argument only when the first one is the error they catch (the table of
/// <see cref="FunctionTable"/> marks it lazy, section 6.12.7), so a failing fallback in the branch that is not taken is never evaluated. The type
/// tests look at the value without coercing it: they reduce their argument to one value by implicit intersection (section 6.12.7), never give an
/// error for an error argument (<c>ISERROR(#N/A)</c> is TRUE) and never calculate anything else.
/// </para>
/// <para>
/// Decisions where the spec is silent. When the first argument of <c>IFERROR</c> or <c>IFNA</c> is not caught, the argument is returned as it was
/// evaluated (a reference stays a reference, as the branches of <c>IF</c> do), so <c>SUM(IFERROR(A1:A3,0))</c> reads the cells; whether it is an error
/// is decided on its reduction to one value, so a multi-cell range that implicit intersection cannot reduce is caught as <c>#VALUE!</c>. An empty
/// fallback (<c>IFERROR(A1,)</c>) is 0, as an empty branch of <c>IF</c> is. The element-wise lifting of dynamic-array formulas is T16.21.08.
/// </para>
/// </remarks>
internal static class InformationFunctions
{
    /// <summary>Binds the logical and information functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.IfError, static call => Catch(call, false));
        bindings.Set(FormulaFunctionId.IfNa, static call => Catch(call, true));
        bindings.Set(FormulaFunctionId.IsBlank, static call => Test(call, static value => value.IsEmpty));
        bindings.Set(FormulaFunctionId.IsNumber, static call => Test(call, static value => value.Kind == CellValueKind.Number));
        bindings.Set(FormulaFunctionId.IsText, static call => Test(call, static value => value.Kind == CellValueKind.Text));
        bindings.Set(FormulaFunctionId.IsLogical, static call => Test(call, static value => value.Kind == CellValueKind.Boolean));
        bindings.Set(FormulaFunctionId.IsError, static call => Test(call, static value => value.Kind == CellValueKind.Error));
        bindings.Set(FormulaFunctionId.IsErr, static call => Test(call, static value => value.Kind == CellValueKind.Error && value.Error != CellError.NA));
        bindings.Set(FormulaFunctionId.IsNa, static call => Test(call, static value => value.Kind == CellValueKind.Error && value.Error == CellError.NA));
        bindings.Set(FormulaFunctionId.Na, static _ => FormulaValue.FromError(CellError.NA));
    }

    // IFERROR (any error) and IFNA (#N/A only): the value, or the fallback, which is evaluated only now.
    private static FormulaValue Catch(FunctionCall call, bool onlyNotAvailable)
    {
        CellValue value = call.Scalar(0);
        bool caught = value.Kind == CellValueKind.Error && (!onlyNotAvailable || value.Error == CellError.NA);
        if (!caught)
        {
            return call.Argument(0);
        }

        return call.IsMissing(1) ? FormulaValue.FromScalar(CellValue.FromNumber(0d)) : call.Argument(1);
    }

    private static FormulaValue Test(FunctionCall call, Func<CellValue, bool> predicate)
    {
        return FormulaValue.FromScalar(CellValue.FromBoolean(predicate(call.Scalar(0))));
    }
}
