// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Cli.Commands;

namespace PowerSharp.Cli.Parsing;

/// <summary>A command line as it was read.</summary>
/// <param name="Command">The command, or <see langword="null"/> when only the help or the version is asked for.</param>
/// <param name="Arguments">What is not an option.</param>
/// <param name="Options">The values of the options that are there, by name; an option without a value has an empty text.</param>
internal sealed record ParsedCommandLine(CommandSpec? Command, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, IReadOnlyList<string>> Options)
{
    /// <summary>Tells whether an option is there.</summary>
    public bool Has(string name)
    {
        return Options.ContainsKey(name);
    }

    /// <summary>Gets the value of an option, or <see langword="null"/>.</summary>
    public string? Get(string name)
    {
        return Options.TryGetValue(name, out IReadOnlyList<string>? values) ? values[^1] : null;
    }

    /// <summary>Gets the values of an option that can be repeated.</summary>
    public IReadOnlyList<string> GetAll(string name)
    {
        return Options.TryGetValue(name, out IReadOnlyList<string>? values) ? values : [];
    }

    /// <summary>Gets the value of an option that has to be there.</summary>
    public string Require(string name)
    {
        return Get(name) ?? throw new UsageException("The command '" + Command!.Name + "' needs the option --" + name + ".");
    }

    /// <summary>Gets a whole number, or <see langword="null"/>.</summary>
    public int? GetNumber(string name, int minimum, int maximum)
    {
        if (Get(name) is not { } text)
        {
            return null;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= minimum && value <= maximum
            ? value
            : throw new UsageException(string.Create(CultureInfo.InvariantCulture, $"The value of --{name} is a whole number from {minimum} to {maximum}."));
    }

    /// <summary>Gets a decimal number with a point, or <see langword="null"/>.</summary>
    public double? GetDecimal(string name, double minimum, double maximum)
    {
        if (Get(name) is not { } text)
        {
            return null;
        }

        return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) && value >= minimum && value <= maximum
            ? value
            : throw new UsageException(string.Create(CultureInfo.InvariantCulture, $"The value of --{name} is a number from {minimum} to {maximum}."));
    }

    /// <summary>Gets one of several words, or <see langword="null"/>.</summary>
    public T? GetChoice<T>(string name, params ReadOnlySpan<(string Word, T Value)> choices)
        where T : struct
    {
        if (Get(name) is not { } text)
        {
            return null;
        }

        var words = new List<string>();
        foreach ((string word, T value) in choices)
        {
            if (string.Equals(word, text, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }

            words.Add(word);
        }

        throw new UsageException("The value of --" + name + " is one of: " + string.Join(", ", words) + ".");
    }
}
