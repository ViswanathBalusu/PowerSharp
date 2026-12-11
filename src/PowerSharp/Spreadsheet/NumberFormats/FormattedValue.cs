// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>The result of formatting a value (spec 16 sections 3.17 and 6.13.3, FR-CHM-371).</summary>
/// <param name="Text">The text Excel shows.</param>
/// <param name="Color">The color of the section that formatted the value, or <see langword="null"/> when the section has none or no section applied.</param>
/// <param name="IsNumber"><see langword="true"/> for a number; <see langword="false"/> for text, booleans and errors.</param>
/// <param name="Overflow"><see langword="true"/> when the selected format cannot show the value (no conditional section matches, a date is outside its date system, or the number is not finite); <paramref name="Text"/> is then the value formatted as <c>General</c>.</param>
public readonly record struct FormattedValue(string Text, NumberFormatColor? Color, bool IsNumber, bool Overflow);
