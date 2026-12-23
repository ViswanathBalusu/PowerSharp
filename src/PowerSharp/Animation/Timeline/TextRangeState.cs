// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>How a range of the text of a shape looks (FR-ANI-462). The record is immutable.</summary>
/// <param name="Start">The start in the text of the shape in UTF-16 units, where a paragraph break counts as one.</param>
/// <param name="Length">The number of UTF-16 units.</param>
public sealed record TextRangeState(int Start, int Length) : AnimatedState;
