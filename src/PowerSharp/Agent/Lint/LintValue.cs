// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// A named value of a lint finding: something the rule measured or found, or a threshold in effect (spec 38 section 7, FR-AIX-162), for
/// example <c>words</c> 148 or <c>font</c> "Comic Sans MS". It also fills the <c>{name}</c> placeholder of the message.
/// </summary>
public sealed record LintValue
{
    /// <summary>Creates a number.</summary>
    /// <param name="name">
    /// The name: 1 to 64 ASCII letters and digits starting with a lowercase letter; put the unit in it when it is not obvious, as in
    /// <c>overflowPoints</c>.
    /// </param>
    /// <param name="number">The number, rounded to what is worth reading.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is not finite.</exception>
    public LintValue(string name, double number)
        : this(name)
    {
        if (!double.IsFinite(number))
        {
            throw new ArgumentOutOfRangeException(nameof(number), number, "The number must be finite.");
        }

        // Adding zero turns negative zero into zero, so that equal numbers give equal text.
        Number = number + 0.0;
    }

    /// <summary>Creates a text, which may come from the document: it is truncated and escaped as in a diagnostic message (FR-DIA-007).</summary>
    /// <param name="name">The name: 1 to 64 ASCII letters and digits starting with a lowercase letter.</param>
    /// <param name="text">The text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid name.</exception>
    public LintValue(string name, string text)
        : this(name)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = MessageText.Sanitize(text);
    }

    private LintValue(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!OperationDescriptor.IsValidName(name))
        {
            throw new ArgumentException(
                "The value name '" + MessageText.Sanitize(name) + "' is not valid: use 1 to 64 ASCII letters and digits starting with a lowercase letter, as in fontSize.",
                nameof(name));
        }

        Name = name;
    }

    /// <summary>Gets the name, unique within the values of a finding.</summary>
    public string Name { get; }

    /// <summary>Gets the number, or <see langword="null"/> when the value is a text.</summary>
    public double? Number { get; }

    /// <summary>Gets the text, truncated and escaped, or <see langword="null"/> when the value is a number.</summary>
    public string? Text { get; }

    /// <summary>Returns the value as the message shows it: the text, or the number in the invariant culture.</summary>
    /// <returns>The text of the value, without its name.</returns>
    public override string ToString()
    {
        return Text ?? Number.GetValueOrDefault().ToString(CultureInfo.InvariantCulture);
    }
}
