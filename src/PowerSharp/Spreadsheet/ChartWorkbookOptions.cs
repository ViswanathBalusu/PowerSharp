// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Options of the workbooks behind charts (spec 16 section 3.19, IR-CHM-005). They are composed into <see cref="LoadOptions.Charts"/> and
/// <see cref="CreateOptions.Charts"/>.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Every value is validated when it is set, so an instance that exists is
/// valid: a value outside its range throws <see cref="ArgumentOutOfRangeException"/> (or <see cref="ArgumentNullException"/> for
/// <see cref="FormatCulture"/>) from the initializer, and <see cref="LoadOptions.Validate"/> and <see cref="CreateOptions.Validate"/> only check
/// that the composed value is not <see langword="null"/>.
/// </para>
/// </remarks>
public sealed record ChartWorkbookOptions
{
    /// <summary>Gets the options with the defaults of spec 16 section 3.19.</summary>
    public static ChartWorkbookOptions Default { get; } = new();

    /// <summary>
    /// Gets whether a chart whose workbook is missing or cannot be read may rebuild a workbook from its caches when its data is edited (spec 16
    /// section 6.9). The default is <see langword="true"/>.
    /// </summary>
    public bool RecoverWorkbookFromCache { get; init; } = true;

    /// <summary>
    /// Gets the culture of number formatting inside the workbook: the <c>TEXT</c> function, built-in formats that depend on the culture and the text
    /// of chart labels that follow cell formats. The default is <see cref="NumberFormatCulture.Invariant"/>; the options never read the culture of
    /// the host.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public NumberFormatCulture FormatCulture
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(FormatCulture));
            field = value;
        }
    } = NumberFormatCulture.Invariant;

    /// <summary>
    /// Gets when the workbook recalculates its formulas. The default is <see cref="CalculationMode.OnRefresh"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of <see cref="CalculationMode"/>.</exception>
    public CalculationMode Calculation
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(Calculation), value, "The value is not a member of CalculationMode.");
            }

            field = value;
        }
    } = CalculationMode.OnRefresh;

    /// <summary>
    /// Gets whether a recalculation evaluates volatile functions (<c>TODAY</c>, <c>NOW</c>, <c>RAND</c>, <c>RANDBETWEEN</c>) unless the call says
    /// otherwise. The default is <see langword="false"/>, so a load or a save does not change values by itself.
    /// </summary>
    public bool RecalculateVolatileFunctions { get; init; }

    /// <summary>
    /// Gets whether a recalculation that finds a circular reference throws <c>FormulaCircularReferenceException</c> (the default). When
    /// <see langword="false"/> the cycle is reported once with <c>PS1611</c> and its cells keep their cached values.
    /// </summary>
    public bool ThrowOnCircularReference { get; init; } = true;

    /// <summary>Gets the most cells that one workbook may hold (default 1,000,000). A workbook that holds more fails to load.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxCells
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxCells));
            field = value;
        }
    } = 1_000_000;

    /// <summary>Gets the most characters of one formula (default 8,192, the limit of Excel). A longer formula is rejected with <c>FormulaSyntaxException</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxFormulaLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxFormulaLength));
            field = value;
        }
    } = 8_192;

    /// <summary>Gets the deepest nesting of one formula expression that the parser and the evaluator accept (default 256).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxEvaluationDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxEvaluationDepth));
            field = value;
        }
    } = 256;
}
