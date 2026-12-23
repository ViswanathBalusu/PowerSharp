// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Animation.Formulas;

namespace PowerSharp.Animation;

/// <summary>A number of a behavior: a constant or a formula (FR-ANI-415).</summary>
internal readonly record struct ValueSource
{
    private readonly double _constant;
    private readonly FormulaEvaluator? _formula;

    /// <summary>Initializes a constant.</summary>
    /// <param name="constant">The number.</param>
    public ValueSource(double constant)
    {
        _constant = constant;
    }

    private ValueSource(FormulaEvaluator formula)
    {
        _formula = formula;
    }

    /// <summary>Reads a number or a formula.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether the text is one that the engine can evaluate.</returns>
    public static bool TryRead(string text, out ValueSource value)
    {
        value = default;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            value = new ValueSource(number);
            return double.IsFinite(number);
        }

        if (!AnimationFormula.TryParse(text, out AnimationFormula? formula) || !FormulaEvaluator.TryCompile(formula, out FormulaEvaluator? evaluator))
        {
            return false;
        }

        value = new ValueSource(evaluator);
        return true;
    }

    /// <summary>Reads the value of a keyframe or of a set behavior.</summary>
    /// <param name="variant">The value.</param>
    /// <param name="value">The value as a number.</param>
    /// <returns>Whether it can be evaluated.</returns>
    public static bool TryRead(AnimVariant variant, out ValueSource value)
    {
        switch (variant)
        {
            case FloatVariant number when float.IsFinite(number.Value):
                // The shortest text gives the number that the file has, 0.1 and not 0.100000001.
                value = new ValueSource(double.Parse(number.Value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
                return true;
            case IntVariant number:
                value = new ValueSource(number.Value);
                return true;
            case BoolVariant flag:
                value = new ValueSource(flag.Value ? 1 : 0);
                return true;
            case StringVariant text:
                return TryRead(text.Value, out value);
            default:
                value = default;
                return false;
        }
    }

    /// <summary>Gets the number.</summary>
    /// <param name="current">The animated place.</param>
    /// <param name="declared">The declared place.</param>
    /// <param name="dollar">The value of <c>$</c>.</param>
    /// <param name="random">The random numbers.</param>
    /// <returns>The number.</returns>
    public double Get(in ShapeVariables current, in ShapeVariables declared, double dollar, in SeededRandom random)
    {
        return _formula is null ? _constant : _formula.Evaluate(current.Bind(in declared, dollar), in random);
    }
}

/// <summary>A keyframe of a number.</summary>
/// <param name="Time">The time, 0 to 1.</param>
/// <param name="Value">The value, or <see langword="null"/> when only the formula gives one.</param>
/// <param name="Formula">The formula that turns the interpolated value into the result, or <see langword="null"/>.</param>
internal readonly record struct NumberFrame(double Time, ValueSource? Value, ValueSource? Formula);

/// <summary>Finds where a progress is between keyframes (FR-ANI-413).</summary>
internal static class ValueInterpolator
{
    /// <summary>Finds the keyframe at or before a progress.</summary>
    /// <typeparam name="T">The type of the keyframes.</typeparam>
    /// <param name="frames">The keyframes; there is at least one.</param>
    /// <param name="timeOf">Gets the time of a keyframe.</param>
    /// <param name="progress">The progress.</param>
    /// <param name="part">The part of the way to the next keyframe.</param>
    /// <returns>The index of the keyframe. The end of the last way belongs to it, so that its formula gives the last value too.</returns>
    public static int Locate<T>(ReadOnlySpan<T> frames, Func<T, double> timeOf, double progress, out double part)
    {
        int index = 0;
        while (index + 1 < frames.Length && timeOf(frames[index + 1]) <= progress)
        {
            index++;
        }

        part = 0;
        if (index == frames.Length - 1)
        {
            if (index > 0 && timeOf(frames[index]) == progress && timeOf(frames[index - 1]) < progress)
            {
                part = 1;
                return index - 1;
            }

            return index;
        }

        double from = timeOf(frames[index]);
        double to = timeOf(frames[index + 1]);
        part = progress <= from ? 0 : (progress - from) / (to - from);
        return index;
    }

    /// <summary>Gets the value of keyframes.</summary>
    /// <param name="frames">The keyframes; there is at least one.</param>
    /// <param name="isDiscrete">Whether each value holds until the next.</param>
    /// <param name="current">The animated place.</param>
    /// <param name="declared">The declared place.</param>
    /// <param name="progress">The progress.</param>
    /// <param name="random">The random numbers.</param>
    /// <returns>The value.</returns>
    public static double Evaluate(ReadOnlySpan<NumberFrame> frames, bool isDiscrete, in ShapeVariables current, in ShapeVariables declared, double progress, in SeededRandom random)
    {
        int index = Locate(frames, static frame => frame.Time, progress, out double part);
        if (isDiscrete && part == 1)
        {
            index++;
            part = 0;
        }

        double value = ValueOf(frames[index], in current, in declared, progress, in random);
        if (part > 0 && !isDiscrete)
        {
            value += (ValueOf(frames[index + 1], in current, in declared, progress, in random) - value) * part;
        }

        // The formula goes with the way that starts at its keyframe, and stays when the last keyframe is not at the end.
        ValueSource? formula = frames[index].Formula ?? (index == frames.Length - 1 && index > 0 && progress > frames[index].Time ? frames[index - 1].Formula : null);
        return formula is { } source ? source.Get(in current, in declared, value, in random) : value;
    }

    private static double ValueOf(in NumberFrame frame, in ShapeVariables current, in ShapeVariables declared, double progress, in SeededRandom random)
    {
        return frame.Value is { } value ? value.Get(in current, in declared, progress, in random) : progress;
    }
}
