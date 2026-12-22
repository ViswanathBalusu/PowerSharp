// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The locks of the user interface on a chart (<c>c:protection</c>). They are kept and never enforced on edits through this library (FR-CHM-006).</summary>
/// <param name="ChartObject">The chart object is locked (<c>c:chartObject</c>).</param>
/// <param name="Data">The data is locked (<c>c:data</c>).</param>
/// <param name="Formatting">The formatting is locked (<c>c:formatting</c>).</param>
/// <param name="Selection">The selection is locked (<c>c:selection</c>).</param>
/// <param name="UserInterface">The user interface is locked (<c>c:userInterface</c>).</param>
public sealed record ChartProtection(bool ChartObject = false, bool Data = false, bool Formatting = false, bool Selection = false, bool UserInterface = false);
