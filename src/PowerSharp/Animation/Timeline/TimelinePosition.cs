// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>A moment of the show of a slide: how many clicks there were, and the time since the last one.</summary>
/// <param name="Step">The number of clicks; 0 is the time before the first one.</param>
/// <param name="Offset">The time since the click, or since the slide came in for step 0.</param>
public readonly record struct TimelinePosition(int Step, TimeSpan Offset);
