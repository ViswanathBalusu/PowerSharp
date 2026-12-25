// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>What the label of a mark says that is not a point of the file: a bin, a branch, or a number of a box.</summary>
/// <param name="Category">The name of the category.</param>
/// <param name="Value">The value, or <see langword="null"/> when the label never shows one.</param>
/// <param name="FormatCode">The number format of the value where the label has none, or <see langword="null"/> for "General".</param>
/// <param name="Own">The settings of this label alone, or <see langword="null"/>.</param>
internal sealed record DataLabelMark(string Category, double? Value, string? FormatCode, DataLabel? Own);
