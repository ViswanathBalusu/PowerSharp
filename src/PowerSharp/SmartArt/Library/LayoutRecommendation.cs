// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>Which layouts are recommended (spec 18 section 6.13).</summary>
/// <param name="Category">The category, or <see langword="null"/> for every one.</param>
/// <param name="MaxResults">The largest number of recommendations.</param>
/// <param name="AllowHiddenNodes">Whether layouts that would not show every level are ranked too.</param>
public sealed record LayoutRecommendationOptions(SmartArtCategory? Category = null, int MaxResults = 3, bool AllowHiddenNodes = false);

/// <summary>A layout that suits a node tree.</summary>
/// <param name="Layout">The layout.</param>
/// <param name="Score">From 0 to 100.</param>
/// <param name="HiddenNodes">The number of nodes deeper than the layout shows.</param>
/// <param name="Reasons">Why, in English.</param>
public sealed record LayoutRecommendation(SmartArtLayout Layout, double Score, int HiddenNodes, IReadOnlyList<string> Reasons);
