// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// A number that decides when a lint rule reports, which <see cref="LintRuleSettings.Thresholds"/> can override (spec 38 FR-AIX-161), for
/// example <c>minFontSize</c> with the default 12, in points.
/// </summary>
public sealed class LintThreshold
{
    /// <summary>Declares a threshold.</summary>
    /// <param name="name">The name: 1 to 64 ASCII letters and digits starting with a lowercase letter, for example <c>minFontSize</c>.</param>
    /// <param name="defaultValue">The value in effect unless the options override it.</param>
    /// <param name="minimum">The smallest value an override may have.</param>
    /// <param name="maximum">The largest value an override may have.</param>
    /// <param name="description">What the number means, with its unit, for example <c>The smallest font size that is not reported, in points.</c></param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid name, or <paramref name="description"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="minimum"/> or <paramref name="maximum"/> is not finite, or <paramref name="defaultValue"/> does not lie between them.
    /// </exception>
    public LintThreshold(string name, double defaultValue, double minimum, double maximum, string description)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentException.ThrowIfNullOrEmpty(description);
        if (!OperationDescriptor.IsValidName(name))
        {
            throw new ArgumentException(
                "The threshold name '" + MessageText.Sanitize(name) + "' is not valid: use 1 to 64 ASCII letters and digits starting with a lowercase letter, as in minFontSize.",
                nameof(name));
        }

        if (!double.IsFinite(minimum))
        {
            throw new ArgumentOutOfRangeException(nameof(minimum), minimum, "The number must be finite.");
        }

        if (!double.IsFinite(maximum))
        {
            throw new ArgumentOutOfRangeException(nameof(maximum), maximum, "The number must be finite.");
        }

        if (!(defaultValue >= minimum && defaultValue <= maximum))
        {
            throw new ArgumentOutOfRangeException(nameof(defaultValue), defaultValue, "The default must be from the minimum to the maximum.");
        }

        Name = name;
        DefaultValue = defaultValue;
        Minimum = minimum;
        Maximum = maximum;
        Description = description;
    }

    /// <summary>Gets the name, unique within the rule.</summary>
    public string Name { get; }

    /// <summary>Gets the value in effect unless the options override it.</summary>
    public double DefaultValue { get; }

    /// <summary>Gets the smallest value an override may have.</summary>
    public double Minimum { get; }

    /// <summary>Gets the largest value an override may have.</summary>
    public double Maximum { get; }

    /// <summary>Gets what the number means, with its unit.</summary>
    public string Description { get; }
}
