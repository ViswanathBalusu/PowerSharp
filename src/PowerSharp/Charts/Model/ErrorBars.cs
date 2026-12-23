// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>The direction of error bars (<c>c:errDir</c>).</summary>
public enum ErrorBarDirection
{
    /// <summary>Along the X axis.</summary>
    X = 0,

    /// <summary>Along the value axis.</summary>
    Y = 1,
}

/// <summary>Which sides error bars have (<c>c:errBarType</c>).</summary>
public enum ErrorBarType
{
    /// <summary>Both.</summary>
    Both = 0,

    /// <summary>Downward.</summary>
    Minus = 1,

    /// <summary>Upward.</summary>
    Plus = 2,
}

/// <summary>How the amount of error bars is computed (<c>c:errValType</c>).</summary>
public enum ErrorBarValueType
{
    /// <summary>Each point has its own amounts.</summary>
    Custom = 0,

    /// <summary>A fixed amount.</summary>
    Fixed = 1,

    /// <summary>A percentage of the value.</summary>
    Percentage = 2,

    /// <summary>A number of standard deviations.</summary>
    StandardDeviation = 3,

    /// <summary>The standard error.</summary>
    StandardError = 4,
}

/// <summary>The error bars of a series in one direction (<c>c:errBars</c>, spec 16 section 3.11).</summary>
public sealed class ErrorBars : ChartElement
{
    private ErrorBarType _type;
    private ErrorBarValueType _valueType = ErrorBarValueType.Fixed;
    private double _value;
    private bool _noEndCap;
    private ChartValues? _plus;
    private ChartValues? _minus;
    private ChartElementFormat? _format;

    internal ErrorBars(ErrorBarDirection direction)
    {
        Direction = direction;
    }

    /// <summary>Gets the direction.</summary>
    public ErrorBarDirection Direction { get; private set; }

    /// <summary>Gets or sets which sides the bars have.</summary>
    public ErrorBarType Type
    {
        get => _type;
        set => SetEnum(ref _type, value);
    }

    /// <summary>Gets or sets how the amount is computed.</summary>
    public ErrorBarValueType ValueType
    {
        get => _valueType;
        set => SetEnum(ref _valueType, value);
    }

    /// <summary>Gets or sets the amount for the value types other than <see cref="ErrorBarValueType.Custom"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double Value
    {
        get => _value;
        set
        {
            ThrowIfInvalid(value);
            _ = ModelProperty.Set(this, ref _value, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the bars end without a cross line.</summary>
    public bool NoEndCap
    {
        get => _noEndCap;
        set => ModelProperty.Set(this, ref _noEndCap, value);
    }

    /// <summary>Gets the custom upward amounts, or <see langword="null"/>.</summary>
    public ChartValues? Plus => _plus;

    /// <summary>Gets the custom downward amounts, or <see langword="null"/>.</summary>
    public ChartValues? Minus => _minus;

    /// <summary>Gets the format of the lines.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gives each point its own amounts, as literals, and sets <see cref="ValueType"/> to <see cref="ErrorBarValueType.Custom"/>.</summary>
    /// <param name="plus">The upward amounts, or <see langword="null"/> for none.</param>
    /// <param name="minus">The downward amounts, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException">An amount is not finite.</exception>
    public void SetCustomValues(IReadOnlyList<double?>? plus, IReadOnlyList<double?>? minus)
    {
        ChartValues? newPlus = Create(ChartDimension.ErrorPlus, plus);
        ChartValues? newMinus = Create(ChartDimension.ErrorMinus, minus);
        using var batch = ChangeBatch.Begin(this);
        ValueType = ErrorBarValueType.Custom;
        SetPart(ref _plus, newPlus);
        SetPart(ref _minus, newMinus);

        static ChartValues? Create(ChartDimension dimension, IReadOnlyList<double?>? amounts)
        {
            if (amounts is null)
            {
                return null;
            }

            var numbers = new NumericValueStore(amounts.Count);
            for (int index = 0; index < amounts.Count; index++)
            {
                if (amounts[index] is { } amount)
                {
                    ThrowIfNotFinite(amount);
                    _ = numbers.TryAdd(index, amount);
                }
            }

            var values = new ChartValues(dimension);
            values.SetContent(ChartValueContent.OfNumbers(null, "General", amounts.Count, numbers));
            return values;
        }
    }

    /// <summary>Lets each point have its own amounts from cells of the workbook, and sets <see cref="ValueType"/> to <see cref="ErrorBarValueType.Custom"/> (FR-CHM-253).</summary>
    /// <param name="plus">The range of the upward amounts, for example <c>Sheet1!$C$2:$C$5</c>, or <see langword="null"/> for none.</param>
    /// <param name="minus">The range of the downward amounts, or <see langword="null"/> for none.</param>
    /// <exception cref="Spreadsheet.FormulaSyntaxException">A text is no reference to cells of the workbook. The error bars stay as they were.</exception>
    /// <exception cref="Spreadsheet.ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetCustomReferences(string? plus, string? minus)
    {
        ChartDataEditor.Run(Chart, editor =>
        {
            ChartValues? newPlus = Create(ChartDimension.ErrorPlus, plus);
            ChartValues? newMinus = Create(ChartDimension.ErrorMinus, minus);
            ValueType = ErrorBarValueType.Custom;
            SetPart(ref _plus, newPlus);
            SetPart(ref _minus, newMinus);

            ChartValues? Create(ChartDimension dimension, string? formula)
            {
                if (formula is null)
                {
                    return null;
                }

                var values = new ChartValues(dimension);
                values.SetContent(ChartValueContent.Empty.WithFormula(ChartValues.RequireReference(editor, formula)));
                editor.Touch(values);
                return values;
            }
        });
    }

    internal static void ThrowIfInvalid(double value)
    {
        if (!(value >= 0 && double.IsFinite(value)))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value must be a finite number that is not negative.");
        }
    }

    /// <summary>Takes the direction of the file.</summary>
    /// <param name="direction">The direction.</param>
    internal void LoadDirection(ErrorBarDirection direction)
    {
        Direction = direction;
    }

    internal void LoadCustomValues(ChartValues? plus, ChartValues? minus)
    {
        SetPart(ref _plus, plus);
        SetPart(ref _minus, minus);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ErrorBars(Direction) { _type = _type, _valueType = _valueType, _value = _value, _noEndCap = _noEndCap };
        copy._plus = cloner.Child(copy, _plus);
        copy._minus = cloner.Child(copy, _minus);
        copy._format = cloner.Child(copy, _format);
        return copy;
    }
}
