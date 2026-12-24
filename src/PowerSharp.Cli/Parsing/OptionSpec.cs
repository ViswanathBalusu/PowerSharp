// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Cli.Parsing;

/// <summary>An option of the command line.</summary>
/// <param name="Name">The name without the hyphens.</param>
/// <param name="Help">What it does, in one line.</param>
/// <param name="Value">What its value is, for the help; or <see langword="null"/> for an option without a value.</param>
/// <param name="Short">The letter of the short form, or <see langword="null"/>.</param>
/// <param name="Repeatable">Whether it can be there more than once.</param>
internal sealed record OptionSpec(string Name, string Help, string? Value = null, char? Short = null, bool Repeatable = false);
