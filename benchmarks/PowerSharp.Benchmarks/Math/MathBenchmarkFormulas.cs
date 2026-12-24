// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Benchmarks.DocumentModel;

namespace PowerSharp.Benchmarks.Equations;

/// <summary>The formulas of the math benchmarks (T19.23.01 to 03) and the timing of actions that take microseconds.</summary>
public static class MathBenchmarkFormulas
{
    /// <summary>A formula of 200 characters with fractions, a root, scripts, a sum, a function, a delimiter and symbols.</summary>
    public const string Typical = @"f(x)=\frac{1}{\sigma\sqrt{2\pi}}e^{-\frac{(x-\mu)^2}{2\sigma^2}}+\sum_{k=0}^n\binom{n}{k}a^{k}b^{n-k}+\left(\frac{\alpha+\beta}{\gamma}\right)^{2}\leq\int_{0}^{\infty}g(t)e^{-st}\,dt+\sin\theta+c_{ij}";

    /// <summary>An equation of 50 characters, not counting the root sign and the fraction bars.</summary>
    public const string FiftyAtoms = @"y=\frac{-b+\sqrt{b^2-4ac}}{2a}+\sum_{i=1}^{n}a_ix^i+\int_0^1f(t)dt+\frac{\alpha+\beta}{\gamma}-u_1v_2+c+d^3=z";

    /// <summary>The number of nodes that <see cref="FiftyAtoms"/> has in the model: 14 in the zone and 26 in the arguments.</summary>
    public const int FiftyAtomsNodes = 40;

    /// <summary>Repeats a short formula up to a length.</summary>
    /// <param name="length">The number of characters.</param>
    /// <returns>The formula.</returns>
    public static string OfLength(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        const string Part = @"x_{1}^{2}+\frac{a+b}{\sqrt{c}}-\alpha\cdot\left(y+1\right)+";
        var text = new StringBuilder(length);
        while (text.Length + Part.Length <= length)
        {
            _ = text.Append(Part);
        }

        return text.Append('x', length - text.Length).ToString();
    }

    /// <summary>Times an action that is too short for one measurement.</summary>
    /// <param name="name">The requirement and what is measured.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <param name="repeat">How often one run does the action.</param>
    /// <param name="budgetMilliseconds">The time budget of one action.</param>
    /// <param name="action">The action.</param>
    /// <returns>The time and the bytes of one action.</returns>
    public static BudgetResult Time(string name, int runs, int repeat, double budgetMilliseconds, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentOutOfRangeException.ThrowIfLessThan(repeat, 1);
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () => repeat,
            count =>
            {
                for (int i = 0; i < count; i++)
                {
                    action();
                }
            });
        return new BudgetResult(name, time / repeat, bytes / repeat, budgetMilliseconds, 0);
    }
}
