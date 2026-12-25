// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Export.Svg;

/// <summary>
/// Commands of a page that are written as a group of their own, so that a script can move them (FR-WEB-161). The scopes that the commands open are closed
/// among them.
/// </summary>
/// <param name="Open">The index of the first command.</param>
/// <param name="Close">The index after the last command.</param>
/// <param name="Name">The value of <c>data-layer</c>, or <see langword="null"/>.</param>
/// <param name="IsText">Whether the group is marked as text with <c>data-text</c>.</param>
internal readonly record struct SvgLayerSegment(int Open, int Close, string? Name, bool IsText = false);

/// <summary>The groups of a page in the order of their first commands, an outer group before those in it. Groups do not overlap otherwise.</summary>
/// <param name="Segments">The groups.</param>
internal sealed record SvgLayerPlan(IReadOnlyList<SvgLayerSegment> Segments);
